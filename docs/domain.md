# Domain

> Bootstrap 2026-12-20 tarihinde, `sirket-karnesi-domain-brief-v2.pdf` (Alan Tanım Dokümanı v2.0) ve
> bootstrap röportajındaki kararlardan dolduruldu. Brief girdidir; bu dosya kuralın kendisidir. İkisi
> çelişirse bu dosya geçerlidir, çelişki R-08 ile yüzeye çıkarılır.

## Ürün ve hedef
**Şirket Karnesi (Company Scorecard):** 5–100 kişilik KOBİ'ler için çok kiracılı bir SaaS yönetim karnesi.
Şirketin verdiği teklifler, kazandığı işler, planladığı ve tahsil ettiği gelir, giderleri ve dönemsel
hedefleri tek zincirde birleşir: `TEKLİF → İŞ → GELİR PLANI SATIRLARI → TAHSİLAT → HEDEF KARŞILAŞTIRMA`.

- **Kurucu ilke:** hedef gerçekleşmesi elle girilmez, zincirden akar. Kullanıcıya çift veri girişi
  yaptıran her tasarım reddedilir.
- **Ne değildir:** CRM değildir (iletişim geçmişi, aktivite takibi, pazarlama yok); muhasebe programı
  değildir (fatura, KDV, resmî defter yok; muhasebe entegrasyonu v2).
- **Personalar:** Şirket Sahibi/GM (karneyi okur, hedef koyar) · Satış Sorumlusu (teklif hattı) ·
  Finans/Operasyon (gelir planı, tahsilat, gider) · Görüntüleyici (salt okur).
- **v1 başarı ölçütleri:** bir pilot şirket 4 hafta canlı kullanır; tekliflerinin ≥ %80'i sistemdedir;
  aylık kapanış ≤ 30 dk sürer; GM karneyi haftada ≥ 2 kez açar; "hedefin neresindeyiz" sorusu Excel'siz
  cevaplanır.
- **v1 kapsamı:** 6 ekran (Karne, Teklif Hattı, İş ve Gelir Planı, Public Teklif Onayı, Giderler,
  Hedefler), zincirin tamamı, token'lı public onay bağlantısı, Excel içe aktarım (müşteri, açık teklif,
  gider; v1'de zorunlu), 4 rol ve RBAC, Redis önbellekli karne, OTel/Grafana, k6 ay sonu paketi,
  haftalık karne e-posta özeti. Kapsam dışı: `docs/architecture.md` "Deliberately out of scope".

## Ubiquitous language
Kodda İngilizce karşılık kullanılır (`docs/conventions.md` "Naming"); sohbet ve belgelerde Türkçe terim.

| Term | Meaning | Notes / not to be confused with |
|---|---|---|
| Kurum (Organization) | Kiracı (tenant). Ürünü kullanan şirket; para birimi, mali yıl başlangıcı, saat dilimi, gider kategorileri onun ayarıdır. | "Müşteri" ile karıştırma: müşteri, kurumun teklif verdiği firmadır. |
| Oturum (Session) | Bir tarayıcıdaki girişten çıkışa kadar süren kimlik: 15 dakikalık erişim anahtarı, her kullanımda dönen tazeleme kanıtı; 7 gün kullanılmazsa ya da açılışından 30 gün sonra biter (spec 0002, ADR-0003). | Aynı tarayıcının sekmeleri tek oturumdur; farklı tarayıcı ve cihazlar ayrı oturumdur. |
| Kullanıcı (User) | Bir kuruma bağlı kişi; rolü: sahip, satış, finans, görüntüleyici. | Public bağlantıyı açan müşteri kullanıcı değildir. |
| Devre dışı (Disabled) | Erişimi Sahip'çe kapatılmış kullanıcı: giremez, rolü değişmez, yeni teklife sorumlu olmaz; kayıtları onda kalır ve adı "(devre dışı)" ekiyle görünür. Yeniden etkinleşince eski parolası ve rolüyle girer (spec 0009). | Silinmiş değildir; kullanıcı silinmez. |
| Davet (Invitation) | Sahip'in (ilk davette işletmecinin) bir kişiyi role çağıran kaydı; tek kullanımlık, süreli bağlantısı kişiye elle iletilir (spec 0008). | Yalnız bekleyen davet saklanır; kabul ya da iptal edilince silinir. Son oluşturan ya da yenileyen Sahip'indir: o Sahip'liği bırakınca iptal olur (spec 0009). |
| Parola yenileme bağlantısı (Password reset link) | Parolasını unutan kullanıcının yeni parola belirlediği tek kullanımlık, 24 saatlik bağlantı. Başka bir Sahip, kurumun tek etkin Sahip'i için işletmeci üretir; kişiye elle iletilir (spec 0011). | Davet değildir: hesap, rol ve kayıtlar aynı kalır. Yalnız bekleyen saklanır; kişinin rolü ya da erişimi değişince, üreten Sahip'liği bırakınca iptal olur. |
| İşletmeci (Operator) | Ürünü işleten kişi; kurumu sunucuda komutla açar, ilk Sahip'in bağlantısını iletir (spec 0008), tek Sahip'in parola yenileme bağlantısını üretir (spec 0011). | Kurumun kullanıcısı ya da rolü değildir. |
| Müşteri (Customer) | Hafif kart: unvan, iletişim, etiketler. Teklif ve işlerin çapası. | CRM kaydı değildir; iletişim geçmişi tutulmaz. |
| Teklif (Quote) | `TKF-YYYY-NNN` kimlikli, sürümlü satış teklifi. | Revizyon ayrı teklif değildir. |
| Revizyon (QuoteRevision) | Teklifin sürüm zincirindeki bir halka (R0, R1, …): tutar, kapsam notu, tarih. | Salt eklenir; son revizyon geçerli olandır. |
| Teklif Hattı (Pipeline) | Açık (sonuçlanmamış) tekliflerin toplamı ve listesi. | Önbelleğe alınmaz (tazelik > hız). |
| Kazanma oranı (Win rate) | Kazanılan / (kazanılan + kaybedilen) teklif; adet ve tutar bazında. | VAZGEÇİLDİ paydaya girmez. |
| İş (Job) | Sözleşme. `İŞ-NNN`. Kazanılan tekliften ya da doğrudan açılır. | Teklif değildir; sözleşme tutarı son revizyonun tutarıdır. |
| Sonuç (Outcome) | Teklifin kapanışı: KAZANILDI, KAYBEDİLDİ ya da VAZGEÇİLDİ. Sonuçlanma günü ve isteğe bağlı not taşır. | Geri alınamaz. |
| Dağıtım şablonu (Allocation template) | Sözleşme tutarını aylara bölme kuralı: tek seferlik / N eşit taksit / aylık tekrarlı (bitişli, süresiz) / elle. | Kodda `Distribution`; spec 0006 tek seferlik, eşit taksit ve elleyi getirdi. |
| Gelir Planı Satırı (RevenueLine) | İşin bir aydaki planlanan tutarı; durum BEKLİYOR veya TAHSİL EDİLDİ. | GECİKTİ durum değildir, hesaplanır (BR-11). |
| Tahsilat (Collection) | Bir gelir satırının TAHSİL EDİLDİ işaretlenmesi: tarih, isteğe bağlı not. | Fatura değildir. |
| Geciken tahsilat (Overdue collection) | Dönemi bitmiş, hâlâ BEKLİYOR olan satır. | Saklanan bir durum değildir. |
| Gerçekleşme (Actual) | Bir ayda tahsil edilen gelirin toplamı (nakit esası, BR-13). | Planlanan gelir değildir. |
| Hedef (Target) | Dönem (ay) × metrik için tutar; v1 metriği: tahsil edilen gelir. Sürüm tarihçeli. | Çeyrek/yıl hedefi ay toplamıdır (roll-up). |
| Gider (Expense) | Tarih, kategori, tutar, açıklama, isteğe bağlı tekrar kuralı. | Tekrarlı gider projeksiyon üretir. |
| Karne (Scorecard) | Hesaplanan görünüm: hedef vs gerçekleşme, açık hat, gelir−gider, geciken tahsilat, ileri projeksiyon. | Varlık değildir; tablo olarak saklanmaz. |
| Projeksiyon | Planlı (BEKLİYOR) gelir satırları + tekrarlı giderlerden ileri ayların görünümü. | Tahmin/senaryo değildir (v3). |
| Public teklif bağlantısı (Public quote link) | Müşterinin girişsiz, tekil ve süreli token ile teklifi görüp onayladığı bağlantı. | Davet bağlantısıyla karıştırma: o, kullanıcı hesabı açar. |
| EventLog | Durum geçişleri, revizyonlar, hedef değişiklikleri, düzeltmeler ve güvenlik olaylarının salt-ekleme kaydı. | Uygulama logu değildir. |
| Dönem (Period) | Takvim ayı, `YYYY-MM`. | Mali yıl başlangıcı çeyrek/yıl roll-up'ını belirler. |

## Business rules
**Teklif**
- **BR-1:** Teklif kimliği `TKF-YYYY-NNN` biçimindedir; NNN kurum ve yıl başına sıralıdır, boşluk bırakılabilir ama tekrar edilmez.
- **BR-2:** Teklif durumları: TASLAK → GÖNDERİLDİ ⇄ REVİZYONDA → KAZANILDI | KAYBEDİLDİ | VAZGEÇİLDİ. Bunun dışında geçiş yoktur; üç son durum değiştirilemez.
  - Son durumlara geçiş (spec 0006): KAZANILDI yalnız GÖNDERİLDİ'den; KAYBEDİLDİ GÖNDERİLDİ ve REVİZYONDA'dan; VAZGEÇİLDİ üç açık durumun hepsinden. REVİZYONDA teklif kazanılmaz, çünkü son sürüm müşteriye gitmemiştir.
  - Süresi dolmuş teklif de kapatılabilir. Kapanan teklif "süresi doldu" görünmez, yaşı sayılmaz ve açık hattın toplamına girmez.
- **BR-3:** Revizyon salt eklenir: ilk sürüm R0'dır, her revizyon numarayı bir artırır; eski sürüm silinmez ve değiştirilmez. Geçerli tutar son revizyonun tutarıdır.
  - Taslak istisnası (spec 0004): teklif TASLAK iken R0'ın alanları düzenlenebilir ve sürüm R0 kalır; ilk gönderimle R0 donar.
  - "Süresi doldu" bir durum değildir: son revizyonun geçerlilik tarihi bugünden önceyse hesaplanır, saklanmaz.
- **BR-4:** KAYBEDİLDİ bir neden koduyla kapanır: fiyat / rakip / zamanlama / diğer. Neden kodu olmadan kayıp kapatılamaz.
- **BR-5:** Kazanma oranı = KAZANILDI / (KAZANILDI + KAYBEDİLDİ), adet ve tutar bazında ayrı; VAZGEÇİLDİ hesaba girmez.
  - Teklif, sonuçlandığı günün takvim çeyreğine yazılır. Oran en yakın tam yüzdeye yuvarlanır (yarım yukarı); kazanılan ve kaybedilen yoksa oran yoktur (spec 0006).

**İş ve gelir planı**
- **BR-6:** Teklif KAZANILDI olduğunda aynı işlemde bir İş açılır; sözleşme tutarı teklifin son revizyon tutarıdır ve teklif işe bağlanır. Bir teklif en çok bir işe dönüşür.
- **BR-7:** Teklifsiz İş (doğrudan sözleşme) açılabilir; zincir varsayılandır, zorunlu değildir.
- **BR-8:** İş durumları: AKTİF → TAMAMLANDI | İPTAL. İPTAL edilen işin BEKLİYOR satırları plandan ve projeksiyondan çıkar; TAHSİL EDİLDİ satırları gerçekleşmede kalır.
- **BR-9:** Dağıtım şablonu gelir satırlarını üretir. Bitişli şablonlarda satır tutarlarının toplamı sözleşme tutarına tam eşittir; yuvarlama farkı son satıra eklenir. Elle düzenleme de bu toplamı korumak zorundadır.
  - Sınırlar (spec 0006): eşit taksit 2–60, elle 1–60 satır; ilk ay bu ay ile 24 ay sonrası arasında, son ay ilk aydan en çok 59 ay sonra. Bir ay planda bir kez geçer, her satır en az 0,01'dir.
  - Taksitler yukarı yuvarlandığında fark birikir ve son satıra pay kalmayabilir. Böyle küçük tutarlar (60 taksitte yaklaşık 18 ₺'ye kadar) o taksit sayısıyla bölünemez; istek reddedilir.
- **BR-10:** Süresiz aylık tekrarlı sözleşmeler ve yıllara sari işler projeksiyonda en çok 12 ay ileriye uzanır.
- **BR-11:** Gelir satırı durumları: BEKLİYOR → TAHSİL EDİLDİ. GECİKTİ saklanmaz: satır BEKLİYOR ise ve dönemi kurumun saat diliminde bitmişse GECİKTİ görünür; gecikme gün sayısı dönem sonundan itibaren sayılır.
- **BR-12:** Kısmi tahsilatta satır ikiye bölünür: tahsil edilen tutar TAHSİL EDİLDİ, kalan tutar aynı dönemde BEKLİYOR olur. Bölünme toplamı değiştirmez ve EventLog'a yazılır.

**Hedef ve karne**
- **BR-13:** Gerçekleşme nakit esaslıdır: tahsil edilen satırın tutarı, **tahsilat tarihinin ayına** yazılır (satırın planlandığı döneme değil). İş ekranı, satırın kendi dönemine katkısını bilgi olarak gösterebilir.
- **BR-14:** Hedef dönem (ay) × metrik başına tek tutardır; v1'de tek metrik tahsil edilen gelirdir. Çeyrek ve yıl hedefi, kurumun mali yıl başlangıcına göre ay hedeflerinin toplamıdır. Elle girilen çeyrek hedefi ay toplamından farklıysa fark uyarıyla gösterilir; hiçbiri diğerini sessizce ezmez.
- **BR-15:** Her hedef değişikliği tarihçede tutulur (kim, ne zaman, eski değer, yeni değer); tarihçe silinmez.
- **BR-16:** Karne bir görünümdür: aylık toplamlar her zaman kaynak kayıtlardan hesaplanır, ayrı tabloda saklanmaz. Önbellek yalnız bu hesabın kopyasıdır.
- **BR-17:** Tekrarlı gider, tekrar kuralına göre gelecek aylara projeksiyon üretir; ait olduğu ayda öneri olarak gelir ve tek tıkla onaylanınca gerçek gider kaydı olur.

**Genel**
- **BR-18:** Tutarlar KDV hariç yönetim rakamlarıdır ve yalnız net gösterilir. v1'de kurum başına tek para birimi vardır.
- **BR-19:** Ay kapanışında kilit yoktur: geçmiş ay düzeltilebilir ve her düzeltme EventLog'a yazılır.
- **BR-20:** Public onay, onaydan önce geçerli revizyonun tutarını ve özetini yeniden gösterir. Onay kaydı (token, revizyon, IP, zaman) değiştirilemez ve teklifi KAZANILDI yapar (BR-6 tetiklenir).
- **BR-21:** EventLog salt eklenir: kayıt güncellenmez ve silinmez.

## Key domain invariants
1. **Kiracı izolasyonu:** hiçbir kullanıcı başka kurumun herhangi bir kaydını göremez ya da değiştiremez. Başka kurumun kaydı her uçta "bulunamadı" (404) olarak görünür.
2. **Çift giriş yok:** gerçekleşme ve karne rakamları yalnız zincirden türetilir; elle "gerçekleşme" girişi yoktur.
3. **Geçmiş yeniden yazılmaz:** revizyonlar, hedef tarihçesi, onay kayıtları ve EventLog salt eklenir (BR-3, BR-15, BR-20, BR-21).
4. **Para tutarlılığı:** bir işin gelir satırlarının toplamı sözleşme tutarına eşittir (BR-9, BR-12); para hiçbir yerde kayan noktalı sayıyla tutulmaz.

## Sensitive areas
1. **Kiracı izolasyonu:** tenant_id filtresi, tenant çözümleme, komşu kiracı verisi, önbellek anahtarları.
2. **Kimlik doğrulama ve RBAC:** giriş, parola, JWT ve yenileme, OIDC, roller ve yetki matrisi (`docs/security.md`).
3. **Public teklif bağlantısı ve onayı:** token üretimi ve saklanması, süre, rate limiting, değiştirilemez onay kaydı. İnternete açık öbür oturumsuz yüzeyler davet ve parola yenileme bağlantılarıdır (alan 2, ADR-0005, ADR-0007).
4. **Excel içe aktarımı:** dosya ve içerik doğrulama, formül enjeksiyonu.
5. **Para hesapları:** gelir dağıtımı (BR-9), kısmi tahsilat (BR-12), gerçekleşme (BR-13), hedef roll-up (BR-14), karne toplamları ve projeksiyon.
