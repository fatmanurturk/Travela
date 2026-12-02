# Şoför kartı .DDD aktarımı

Firma yöneticisinin akışı: **Personel → şoför profili → Takograf dosyası yükle → sonucu gör.**
İlk dosyada, dosyadan okunan kart sahibi ve kart kimliği gösterilir. Yönetici belge/kart
üzerinden seçili personelle ilişkisini açıkça onaylar. Ad benzerliğiyle bağlantı kurulmaz.
Sonraki yüklemelerde aynı kart kimliği aranır; kart yenileme/değiştirme için bu sürümde
otomatik bağlantı değiştirme yoktur. Gerekçeli ayrı bir yönetim süreci gerekir.

**Teslim sınırı:** orijinal, kart okuyucudan alınmış ve kullanımı yetkilendirilmiş bir
dosya bu çalışma ortamında yoktur. Gerçek kart kabul testi henüz doğrulanmamıştır.
Sentetik ikili biçim testleri geçmiştir. Bunlar gerçek dosya kabul testinin yerine geçmez.
Bu sınır kapatılmadan tüm kart üreticileri için üretim uyumluluğu ilan edilmemelidir.

## Ayrıştırıcı ve destek

- `way-platform/tachograph-go` **v0.18.2**, commit
  `95ca68093ad6e7d25deb7c0de0c45a3c9abcedab`; MIT lisansı
  `tools/tachograph-bridge/THIRD_PARTY_LICENSE.txt` içinde korunur. Lisans kullanım ve
  dağıtıma izin verir; telif/lisans bildirimi dağıtıma dahil edilmelidir.
- Kaynak deposu, sürümlenmiş Go modülü, testler ve bakım geçmişi incelendi.
  Bağımlılık sürümleri `go.mod`/`go.sum` ile sabittir. Lisans dağıtımda korunmalıdır.
  Proje bir bakım garantisi sunmaz; bulunan davranışlar adaptör testleriyle sınırlandırıldı.
- Yerel Go adaptörü özgün ikili dosyayı standart girdiden alır. ASP.NET yalnız bu
  adaptörün çıktısını kabul eder. Kullanıcı JSON'u hiçbir aktarım yoluna girmez.
- Bu sürüm **G1 uygulaması, kart yapısı 00.00, şoför kartı** TLV dosyalarını hedefler.
  G2, G2v2, çift G1/G2 indirmeler, başka kart türleri, araç ünitesi ve tanınmayan
  yapılar reddedilir. G2 kartın G1 uyumluluk indirmesinde yalnız G1 verisi bulunabilir;
  dosya fiziksel kartın daha yeni neslini tek başına kanıtlamaz.
- EF uygulama/kart kimliği ve dairesel faaliyet kayıtları zorunludur; son kart indirme
  zamanı varsa çıkarılır. Bu alan önceki indirme zamanını gösterebilir ve dosya kesim
  zamanı yerine kullanılmaz. En yeni günün son faaliyetinin bitişi bilinmediği için
  son değişiklikten sonra faaliyet üretilmez. Sabit kesim zamanı son değişikliktir.
- TLV uzunlukları, nesil, tekrar eden bloklar, uygulama uzunluğu, dairesel kayıt
  zinciri/pointer/uzunlukları, faaliyet zaman sırası ve içerik sınırları denetlenir.
  Geçersiz bir gün varsa dosyanın tamamı reddedilir; kurtarma/sessiz atlama yoktur.
- Upstream hazır faaliyet listesi geçerli `0x0000` gece yarısı kaydını atlayabildiği
  için adaptör özgün bitleri ayrıca korur ve denetler. Diğer çalışma, hazır bekleme,
  sürüş ve ortak **mola/dinlenme** anlamı korunur. Mola/dinlenme kesin iki türe
  ayrılmaz. Kart takılı değil işareti konservatif olarak `Unknown` olur; dinlenme
  kabul edilmez. Çok şoför işareti de korunur.
- **Dijital imza doğrulanmaz.** Her kabul edilen dosyada `NotVerified` saklanır ve
  arayüzde gösterilir. ERCA güven zinciri veya sertifika doğrulama kurulumu yapılmadı.
  Okunabilir içerik, doğrulanmış kaynak veya yasal uygunluk anlamına gelmez.

Biçim kaynakları, 02.12.2026 incelemesi:

- [1360/2002, Annex IB](https://eur-lex.europa.eu/eli/reg/2002/1360/oj/eng): G1 teknik temel.
  EUR-Lex erişimi robot doğrulamasıyla sınırlandı.
- [2016/799, resmî metin](https://www.legislation.gov.uk/eur/2016/799/pdfs/eur_20160799_2016-05-26_en.pdf):
  Appendix 1 §2.1, §2.9, §2.17, kart kimliği; Appendix 7 §3.4.2 TLV;
  Appendix 15 G1/G2 uyumluluk ve indirme ayrımı. Yeni nesiller destek kapsamına alınmadı.
- [Ayrıştırıcı kaynağı](https://github.com/way-platform/tachograph-go/tree/95ca68093ad6e7d25deb7c0de0c45a3c9abcedab)
  ve aynı sürümdeki veri sözlüğü tanımları adaptör için incelendi.

## Kayıt, firma ve izinler

`Company`, `trip.view` ve `trip.update` politikaları korunur. Firma oturumdan çözülür;
şoför dosya okunmadan ve işlem kilidi altında yeniden doğrulanır. Dosya en fazla 4 MiB;
okuyucu çıktısı/süresi ve faaliyet sayısı ayrıca sınırlıdır. İstemci uzantısı yeterli
değildir: içeriğin ikili kart biçimine uyması gerekir.

`TachographUploads` özel SQL depoda özgün dosyayı, SHA-256'yı, kullanıcı/zamanı, kartı,
ayrıştırıcı sürümünü, özgün faaliyet bitlerini içeren ayrıştırma sonucunu ve işlem
sonucunu saklar. Dosya statik dizine yazılmaz; ham dosya indirme ucu veya herkese açık
URL yoktur. Veritabanı/yedek erişimi mevcut altyapı yetkileriyle sınırlandırılmalıdır.
Kart bağlantısı, kabul/red ve aktarım `DriverDutyAudits` içinde izlenir.

Aynı firma/şoför/hash için tek yükleme vardır. Firma kilidi eşzamanlı yüklemeleri
sıralar. Farklı dosyalardaki aynı faaliyetlerin yalnız örtüşmeyen kısımları eklenir;
aynı dakika iki kez sayılmaz. Tür, kart takılılığı veya ekip işareti çelişirse tüm
dosya `Conflict` sonucu alır, kaynak dosya korunur ve eski kayıtlar değiştirilmez.
Örtüşmede ikinci dosyanın özgün kayıtları da kendi `ParsedJson` alanında korunur.

## Eski veriler ve değerlendirme

Elle faaliyet ekleme/düzeltme/geçersiz kılma, JSON aktarımı, ayrı tamlık beyanı,
araç hareket çizelgesi, şoför faaliyet planı ve ekip onay uçları **410** döndürür.
Arayüzden formlar ve örnek JSON kaldırılmıştır. Eski faaliyet, beyan, plan, audit ve
değerlendirme tabloları korunur; veri yeniden etiketlenmez ve silinmez.
Yeni hesap yalnız `Source=DDD` ve kabul edilmiş dosyaya bağlı faaliyetleri kullanır.
Özgün kanıt ve DDD faaliyetleri veri katmanında da değiştirme/silmeye kapalıdır.

Aynı `DriverDutyService` ve `DriverDutyEngine` oluşturma/düzenleme ön kontrolünde ve
sefer detayında kullanılır. Ön kontrol kayıt, plan veya onay üretmez. Seçim/saat
değişince eski istemci sonucu hemen gizlenir, istek iptal edilir ve yenilenir.

- Dosya kapsamı sabit kesim zamanından okunur; kapsam boşluğu, kapsam içi bilinmeyen
  faaliyet, dosya sonrası bilinmeyen süre ve 60 dakikalık ürün güncellik eşiği ayrıdır.
  Yükleme tamlık kanıtı değildir. Ürün güncellik eşiği yasal dinlenme kuralı değildir.
- Bitişik aynı faaliyetler kaynak dosya sınırından bağımsız hesapta birleştirilir;
  özgün dosya ve kayıt kaynakları değiştirilmez. Gerçek kesinti/bilinmeyen süre birleşmez.
- Geçmiş bulgular ayrıntılarda görünür. Mevcut atamaya sayaç etkisi sonraki kayıtlı
  molalar/dinlenmeler ve ilgili 24 saat/14 gün pencereleri üzerinden hesaplanır.
  Geçmiş ihlal seferi kalıcı engellemez. Çözümlenmemiş geçmiş sayaç etkisi, gelecekte
  sürüş varsayılmadan sınırlama olarak gösterilir.
- Atama çakışmaları, dosya sorunları, veri eksikleri, sürüş/dinlenme ve kapsam
  sınırlamaları ayrı kategorilerdir. Tek sonraki işlem sunulur.
- Kalkış-varış süresi sürüş değildir. Şoförlere eşit süre dağıtılmaz. Bilinmeyen
  süreler dinlenme değildir. Dosya gelecekteki seferi veya çok şoför rejimini onaylamaz.

Kural sürümü: `TR-KTY98-DDD-2026.12-v2`. [KGM resmî metni, madde 98](https://www.kgm.gov.tr/SiteCollectionDocuments/KGMdocuments/trafik/kanunyonetmelik/trafikyonetmelik.pdf)
yeniden incelendi: kesintisiz sürüş/mola, kayan günlük sürüş, normal dinlenme ve
birleşik iki hafta sınırları mevcut merkezi motorun temelidir. Azaltma, telafi,
feribot/tren, özel/uluslararası ve çok şoför istisnaları desteklenmez. İki hafta
kontrolünün kayan pencere yorumu kesin yasal sonuç olarak kullanılmaz.
[Güncel konsolide metne](https://www.mevzuat.gov.tr/mevzuat?MevzuatNo=8182&MevzuatTur=7&MevzuatTertip=5)
erişim doğrulanamadı. Bu nedenle `CurrentConsolidationConfirmed=false` korunur;
konfigürasyonla kesin uygunluk açılmaz.

## Kurulum ve migration

.NET 10, mevcut SQL Server ve **Go 1.25 veya üzeri** gerekir. Go yalnız okuyucuyu
derlemek içindir; dağıtımda üretilen yerel binary yeterlidir. Binary kullanıcıların
yazabildiği veya herkese açık bir dizine konmamalıdır.

```powershell
powershell -File scripts/build-tachograph.ps1
dotnet build backend/Travela.API.csproj -c Release
dotnet ef database update --project backend/Travela.API.csproj --configuration Release
npm.cmd --prefix frontend run build
```

Varsayılan okuyucu `backend/tools/tachograph-bridge.exe` (Linux: uzantısız) konumudur.
Publish sırasında `tools` altına kopyalanır. Başka kurulumda `DriverDuty:ParserPath`
veya `DriverDuty__ParserPath` **mutlak dosya yoluna** ayarlanabilir. Okuyucu yoksa
yükleme 503 ve anlaşılır kurulum mesajı döndürür; taklit veri üretilmez.

`20261202123325_AddDriverCardDddEvidence` iki tablo ve faaliyet kaynak ilişkilerini
ekler; eski kayıtlar kalır. Önceki iki driver-duty migration'ı da zincirde gereklidir.
Kanıt bulunan veritabanında Down geri dönüşü engellenir. Bu çalışmada ana uygulama
veritabanına migration uygulanmadı; geçici SQL veritabanında yükseltme test edildi.

## Testler ve açık kabul koşulu

```powershell
cd tools/tachograph-bridge
go test -v ./...
cd ../..
dotnet run --project tests/Travela.ReservationTests -c Release -- --driver-duty-unit
dotnet run --project tests/Travela.ReservationTests -c Release -- --driver-import-unit
dotnet run --project tests/Travela.ReservationTests -c Release -- --driver-precheck-unit
dotnet run --project tests/Travela.ReservationTests -c Release -- --driver-duty-tests
npm.cmd --prefix frontend test
cd frontend
npx.cmd playwright test tests/browser/driver-duty.spec.mjs
```

Son çalıştırmalar: 20 motor, 15 aktarım, 10 ön kontrol birim kontrolü; 37 SQL/API
kontrolü; 60 genel ön yüz testi; 390/1440 px'de 7 tarayıcı testi geçti.
Go ikili biçim/kart yokluğu/bozuk kayıt testleri geçti. Kaynak anonimleştirme
örneğinin reddi ayrıca test edildi. **Gerçek orijinal kart testi çalışmadı/atlandı.**
Kullanılan iki örneğin niteliği `tools/tachograph-bridge/testdata/README.md` içinde
açıklanır; hiçbir sentetik örnek gerçek kart dosyası olarak raporlanmaz.

Backend ve frontend Release derlemeleri başarılıdır; EF modelinde bekleyen değişiklik
yoktur. Değiştirilen sürüş takibi dosyalarının lint kontrolü temizdir. Genel frontend
lint kontrolü, bu değişiklik dışındaki `PassengerTicketCard.tsx:49` hook hatasıyla
başarısızdır; proje genelindeki mevcut uyarılar da korunmuştur.

Kabul testini kapatmak için yetkilendirilmiş, değiştirilmemiş bir G1 şoför kartı
dosyasını depo dışında tutup `TRAVELA_REAL_DRIVER_DDD` ortam değişkenini o dosyaya
ayarlayın; Go ve aktarım testlerini tekrar çalıştırın. Test çıktısı kişisel kimlik
ve faaliyet dökümü yazmaz. Farklı üretici dosyaları ayrıca denenmelidir.
