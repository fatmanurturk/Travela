package main

import (
	"encoding/binary"
	tacho "github.com/way-platform/tachograph-go"
	"os"
	"testing"
	"time"
)

func fixture(t *testing.T) []byte {
	t.Helper()
	b, e := os.ReadFile("testdata/anonymized-g1.ddd")
	if e != nil {
		t.Fatal(e)
	}
	return b
}
func TestSpecificationBinary(t *testing.T) {
	b, e := os.ReadFile("testdata/spec-g1.ddd")
	if e != nil {
		t.Fatal(e)
	}
	raw, e := tacho.Unmarshal(b)
	if e != nil {
		t.Fatal("upstream binary parsing:", e)
	}
	file, e := tacho.Parse(raw)
	if e != nil {
		t.Fatal("upstream semantic parsing:", e)
	}
	if file.GetDriverCard().GetTachograph() == nil {
		t.Fatal("no Gen1 application")
	}
	parsed, e := parse(b)
	if e != nil {
		t.Fatal("bridge parsing:", e)
	}
	if len(parsed.Intervals) < 100 || parsed.SignatureStatus != "NotVerified" {
		t.Fatal("missing activities/signature distinction")
	}
	midnight := false
	for _, i := range parsed.Intervals {
		if i.Raw == 0 && i.Kind == "BreakRest" && i.Start.Hour() == 0 {
			midnight = true
		}
		if i.End.After(parsed.Cutoff) {
			t.Fatal("open activity was extended")
		}
	}
	if !midnight {
		t.Fatal("valid midnight zero bitfield was dropped")
	}
	if parsed.Cutoff.Location() != time.UTC {
		t.Fatal("UTC lost")
	}
}

func spec(t *testing.T) []byte {
	t.Helper()
	b, e := os.ReadFile("testdata/spec-g1.ddd")
	if e != nil {
		t.Fatal(e)
	}
	return b
}
func efOffset(t *testing.T, b []byte, tag uint16) int {
	t.Helper()
	for p := 0; p < len(b); {
		n := int(binary.BigEndian.Uint16(b[p+3 : p+5]))
		if binary.BigEndian.Uint16(b[p:p+2]) == tag {
			return p + 5
		}
		p += 5 + n
	}
	t.Fatal("missing EF")
	return 0
}
func TestAbsentCardAndTruncatedRecords(t *testing.T) {
	b := spec(t)
	a := efOffset(t, b, 0x0504)
	// First record's midnight break/rest explicitly has p=1 (not inserted).
	b[a+4+12] = 0x20
	out, e := parse(b)
	if e != nil {
		t.Fatal(e)
	}
	if out.Intervals[0].Kind != "Unknown" || out.Intervals[0].Inserted {
		t.Fatal("absent card became rest")
	}
	b = spec(t)
	a = efOffset(t, b, 0x0504)
	binary.BigEndian.PutUint16(b[a+2:a+4], 0xffff)
	if _, e := parse(b); e == nil {
		t.Fatal("invalid ring pointer accepted")
	}
	b = spec(t)
	a = efOffset(t, b, 0x0504)
	binary.BigEndian.PutUint16(b[a+4+12:a+4+14], 0x07ff)
	if _, e := parse(b); e == nil {
		t.Fatal("invalid minute accepted")
	}
	b = spec(t)
	a = efOffset(t, b, 0x0504)
	binary.BigEndian.PutUint16(b[a+4+2:a+4+4], 13)
	if _, e := parse(b); e == nil {
		t.Fatal("truncated record accepted")
	}
	b = spec(t)
	app := efOffset(t, b, 0x0501)
	b[app] = 2
	if _, e := parse(b); e == nil || e.Error() != "UnsupportedCard" {
		t.Fatal("non-driver card accepted")
	}
}

func TestExternalRealCard(t *testing.T) {
	path := os.Getenv("TRAVELA_REAL_DRIVER_DDD")
	if path == "" {
		t.Skip("original hardware card not supplied; spec fixtures do not verify real-card acceptance")
	}
	b, e := os.ReadFile(path)
	if e != nil {
		t.Fatal("external card could not be read")
	}
	if _, e := parse(b); e != nil {
		t.Fatal("external card rejected; no personal data logged")
	}
}

func TestRejectInconsistentUpstreamAnonymousSample(t *testing.T) {
	// The upstream anonymizer changes record lengths and wraps minute counters.
	// We deliberately reject that sample rather than conceal data loss.
	if _, e := parse(fixture(t)); e == nil {
		t.Fatal("inconsistent anonymous sample accepted")
	}
}

func TestInvalidFiles(t *testing.T) {
	cases := map[string][]byte{"json": []byte(`{"activities":[]}`), "truncated": fixture(t)[:20], "vu": {0x76, 1, 0, 0, 0}, "empty": {}}
	for n, b := range cases {
		t.Run(n, func(t *testing.T) {
			if _, e := parse(b); e == nil {
				t.Fatal("accepted unsupported input")
			}
		})
	}
	b := append([]byte(nil), fixture(t)...)
	b[2] = 2
	if _, e := parse(b); e == nil || e.Error() != "UnsupportedGeneration" {
		t.Fatal("generation 2 accepted")
	}
	b = append([]byte(nil), fixture(t)...)
	b = append(b, b[:30]...)
	if _, e := parse(b); e == nil {
		t.Fatal("duplicate TLV accepted")
	}
}
