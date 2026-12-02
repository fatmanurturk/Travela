// Local binary-only adapter. No network calls, filenames, or personal data in diagnostics.
package main

import (
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"sort"
	"strconv"
	"strings"
	"time"

	tacho "github.com/way-platform/tachograph-go"
)

const version = "way-platform/95ca68093ad6+travela-g1-v1"

type interval struct {
	Start    time.Time `json:"start"`
	End      time.Time `json:"end"`
	Kind     string    `json:"kind"`
	Inserted bool      `json:"inserted"`
	Crew     bool      `json:"crew"`
	Raw      int       `json:"raw"`
}
type result struct {
	ParserVersion   string     `json:"parserVersion"`
	CardIdentity    string     `json:"cardIdentity"`
	HolderName      string     `json:"holderName"`
	DownloadedAt    *time.Time `json:"downloadedAt"`
	Cutoff          time.Time  `json:"cutoff"`
	SignatureStatus string     `json:"signatureStatus"`
	Intervals       []interval `json:"intervals"`
}

func parse(data []byte) (*result, error) {
	if len(data) < 5 {
		return nil, errors.New("Unreadable")
	}
	if data[0] == 0x76 {
		return nil, errors.New("VehicleUnit")
	}
	// Reject duplicate TLVs, incomplete bodies and newer generations before semantic decoding.
	blocks := map[uint32][]byte{}
	for p := 0; p < len(data); {
		if p+5 > len(data) {
			return nil, errors.New("Unreadable")
		}
		tag := uint32(data[p])<<16 | uint32(data[p+1])<<8 | uint32(data[p+2])
		n := int(binary.BigEndian.Uint16(data[p+3 : p+5]))
		p += 5
		if n == 0 || p+n > len(data) {
			return nil, errors.New("Unreadable")
		}
		if data[p-3] > 1 {
			return nil, errors.New("UnsupportedGeneration")
		}
		if _, ok := blocks[tag]; ok {
			return nil, errors.New("Unreadable")
		}
		blocks[tag] = data[p : p+n]
		p += n
	}
	app := blocks[0x050100]
	if len(app) != 10 {
		return nil, errors.New("UnsupportedCard")
	}
	if app[0] != 1 {
		return nil, errors.New("UnsupportedCard")
	}
	if app[1] != 0 || app[2] != 0 {
		return nil, errors.New("UnsupportedGeneration")
	}
	activity := blocks[0x050400]
	if len(activity) != int(binary.BigEndian.Uint16(app[5:7]))+4 {
		return nil, errors.New("Unreadable")
	}
	raw, err := tacho.Unmarshal(data)
	if err != nil {
		return nil, errors.New("Unreadable")
	}
	parsed, err := tacho.Parse(raw)
	if err != nil || parsed.GetDriverCard() == nil {
		return nil, errors.New("Unreadable")
	}
	g1 := parsed.GetDriverCard().GetTachograph()
	if g1 == nil || g1.GetIdentification() == nil || g1.GetDriverActivityData() == nil {
		return nil, errors.New("Unreadable")
	}
	id := g1.GetIdentification()
	// The original 16-byte card number plus issuing state identifies this exact card.
	identification := blocks[0x052000]
	if len(identification) != 143 {
		return nil, errors.New("Unreadable")
	}
	number := string(identification[1:17])
	if strings.TrimSpace(number) == "" {
		return nil, errors.New("Unreadable")
	}
	for _, b := range []byte(number) {
		if b < 32 || b > 126 {
			return nil, errors.New("Unreadable")
		}
	}
	out := &result{ParserVersion: version, CardIdentity: strconv.Itoa(int(identification[0])) + ":" + number,
		HolderName: strings.TrimSpace(id.GetCardHolderFirstNames().GetValue() + " " + id.GetCardHolderSurname().GetValue()), SignatureStatus: "NotVerified", Intervals: []interval{}}
	if d := g1.GetCardDownload().GetTimestamp(); d != nil && d.IsValid() && d.GetSeconds() > 0 {
		v := d.AsTime().UTC()
		out.DownloadedAt = &v
	}
	days := g1.GetDriverActivityData().GetDailyRecords()
	if len(days) == 0 || len(days) > 4096 {
		return nil, errors.New("Unreadable")
	}
	rawDays, err := activityBytes(activity)
	if err != nil || len(rawDays) != len(days) {
		return nil, errors.New("Unreadable")
	}
	sort.Slice(days, func(i, j int) bool {
		return days[i].GetActivityRecordDate().AsTime().Before(days[j].GetActivityRecordDate().AsTime())
	})
	var previous time.Time
	for dayIndex, day := range days {
		bytes := rawDays[day.GetActivityRecordDate().GetSeconds()]
		if !day.GetValid() || len(bytes) < 14 || len(bytes)%2 != 0 || int(day.GetActivityRecordLength()) != len(bytes) || !day.GetActivityRecordDate().IsValid() {
			return nil, errors.New("Unreadable")
		}
		date := day.GetActivityRecordDate().AsTime().UTC()
		if date.Hour() != 0 || date.Minute() != 0 || date.Second() != 0 || !previous.IsZero() && !date.After(previous) {
			return nil, errors.New("Unreadable")
		}
		previous = date
		// Read the original bitfields: 0x0000 is a VALID inserted break/rest at midnight.
		// The upstream convenience list drops that value, so cannot represent it faithfully.
		changes := make([]uint16, 0, (len(bytes)-12)/2)
		for p := 12; p < len(bytes); p += 2 {
			bits := binary.BigEndian.Uint16(bytes[p : p+2])
			minute := int(bits & 0x7ff)
			if minute > 1439 || len(changes) > 0 && minute < int(changes[len(changes)-1]&0x7ff) {
				return nil, errors.New("Unreadable")
			}
			changes = append(changes, bits)
		}
		if len(changes) > 1440 || len(changes) == 0 || changes[0]&0x7ff != 0 {
			return nil, errors.New("Unreadable")
		}
		for i, bits := range changes {
			start := date.Add(time.Duration(bits&0x7ff) * time.Minute)
			end := date.Add(24 * time.Hour)
			if i+1 < len(changes) {
				end = date.Add(time.Duration(changes[i+1]&0x7ff) * time.Minute)
			} else if dayIndex == len(days)-1 {
				// Newest day's last state has no measured end. Do not extend it to midnight,
				// upload time, or the previous-download timestamp.
				out.Cutoff = start
				continue
			}
			if !end.After(start) {
				continue
			}
			inserted := bits&0x2000 == 0
			kind := []string{"BreakRest", "Availability", "OtherWork", "Driving"}[(bits>>11)&3]
			if !inserted {
				kind = "Unknown"
			}
			out.Intervals = append(out.Intervals, interval{start, end, kind, inserted, bits&0x4000 != 0, int(bits)})
			if len(out.Intervals) > 100000 {
				return nil, errors.New("TooLarge")
			}
		}
	}
	if len(out.Intervals) == 0 || out.Cutoff.IsZero() {
		return nil, errors.New("NoActivities")
	}
	return out, nil
}

// Validate the complete cyclic record chain against both pointers. Retain original
// bitfields because the upstream semantic decoder omits midnight's 0x0000 value.
func activityBytes(ef []byte) (map[int64][]byte, error) {
	bad := errors.New("Unreadable")
	if len(ef) < 18 {
		return nil, bad
	}
	oldest, newest := int(binary.BigEndian.Uint16(ef[:2])), int(binary.BigEndian.Uint16(ef[2:4]))
	ring := ef[4:]
	size := len(ring)
	if oldest >= size || newest >= size {
		return nil, bad
	}
	read := func(pos, n int) []byte {
		out := make([]byte, n)
		for i := range out {
			out[i] = ring[(pos+i)%size]
		}
		return out
	}
	result := map[int64][]byte{}
	seen := map[int]bool{}
	pos := oldest
	prevLength := 0
	total := 0
	for {
		if seen[pos] {
			return nil, bad
		}
		seen[pos] = true
		header := read(pos, 12)
		n := int(binary.BigEndian.Uint16(header[2:4]))
		if n < 14 || n%2 != 0 || n > size || total+n > size || prevLength > 0 && int(binary.BigEndian.Uint16(header[:2])) != prevLength {
			return nil, bad
		}
		bytes := read(pos, n)
		date := int64(binary.BigEndian.Uint32(bytes[4:8]))
		if _, ok := result[date]; ok {
			return nil, bad
		}
		result[date] = bytes
		if pos == newest {
			break
		}
		total += n
		prevLength = n
		pos = (pos + n) % size
	}
	return result, nil
}

func main() {
	defer func() {
		if recover() != nil {
			fmt.Fprintln(os.Stderr, "Unreadable")
			os.Exit(1)
		}
	}()
	data, err := io.ReadAll(io.LimitReader(os.Stdin, 4*1024*1024+1))
	if err != nil || len(data) > 4*1024*1024 {
		fmt.Fprintln(os.Stderr, "TooLarge")
		os.Exit(1)
	}
	out, err := parse(data)
	if err != nil {
		fmt.Fprintln(os.Stderr, err.Error())
		os.Exit(1)
	}
	if json.NewEncoder(os.Stdout).Encode(out) != nil {
		os.Exit(1)
	}
}
