# Spec 0003 — Kiracı izolasyonu ve rol yetkileri

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: done

## Intent
Bir kurumun kullanıcıları yalnız kendi kurumlarının verisini görür. Her rol de yalnız yetki matrisinin izin verdiği işi yapar.
Bu kural ekranlara tek tek bırakılmaz, sistemin tek bir yerinde zorlanır. Böylece sonra gelecek Teklif, İş, Gider ve Hedef ekranları korumayı kendiliğinden alır.

Başarının ölçüsü:
- Başka kurumun kaydı her zaman "bulunamadı" olarak görünür; varlığı sezilmez.
- Dört rol ve iki kurumla yapılan her deneme, yetki matrisiyle bire bir aynı sonucu verir.
- Her yetkisiz deneme silinemeyen olay kaydına düşer.

Kuralın görünür hedefi küçük, salt okunur bir **Ayarlar → Kullanıcılar** ekranıdır. Yalnız kurumun sahibi görür.

Bilinçli olarak yapılmayanlar:
- Kullanıcı davet etme, rol değiştirme, devre dışı bırakma.
- Teklif, İş, Gider, Hedef ekranları ve onların kayıt düzeyindeki sahiplik kuralları.
- Veritabanı rolü yetkileri (B-10).

## Requirements
1. **Kurum sınırı.** Kurumun her kaydı tek bir kuruma aittir.
   - Kullanıcı yalnız kendi kurumunun kayıtlarını görür ve değiştirir.
   - Bu kural her iş kaydı için otomatik geçerlidir. Yeni bir ekran ya da işlev bu kuralı ayrıca hatırlamak zorunda değildir ve atlayamaz.
   - Kurum bağlamı olmadan hiçbir iş kaydı okunmaz ya da yazılmaz. Bağlam yoksa işlem durur, "her şeyi" döndürmez.
   - Tek istisna giriştir: e-postanın hangi kuruma ait olduğu, giriş sırasında kurumlar arasında aranır (spec 0002).
2. **Başka kurumun kaydı "bulunamadı"dır.** Başka kurumun kaydını isteyen kullanıcı, hiç var olmayan bir kaydı istemiş gibi yanıt alır.
   Durum, gövde ve başlıklar ikisinde aynıdır; yanıttan kaydın başka bir kurumda var olduğu anlaşılamaz.
   Biçimi bozuk bir kayıt kimliği de aynı "bulunamadı" yanıtını alır.
3. **Rol yetkileri bir izin listesidir.** Bir rol yalnız matriste açıkça izin verilen işlevleri kullanabilir.
   - Matriste yazmayan her şey reddedilir. İzni tanımlanmamış yeni bir işlev, kimseye açık değildir.
   - Matris (v1, bu spec'in eklediği "Ayarlar / Kullanıcılar" sütunuyla):

     | Rol | Teklif | İş / Gelir | Gider | Hedef | Karne | Ayarlar / Kullanıcılar |
     |---|---|---|---|---|---|---|
     | Sahip | tümü | tümü | tümü | yaz | tümü | okuma |
     | Satış | kendi teklifleri (okuma + yazma) | okuma | — | — | okuma | — |
     | Finans | okuma | tahsilat işler | tümü | — | okuma | — |
     | Görüntüleyici | — | — | — | — | okuma | — |

     Bu spec'te çalışan işlevler yalnız Karne ve Kullanıcılar'dır. Diğer sütunlar, kendi spec'lerinde gelen işlevlere aynı kuralla uygulanır.
4. **İki tür ret.**
   - *İşlev düzeyinde ret:* rolün hiç yetkisi olmayan bir işlev "yetki yok" yanıtı alır. Yanıt geneldir; kayıt hakkında bilgi taşımaz.
     Bu yanıt, istenen kayıt var olsa da olmasa da, başka kurumda olsa da aynıdır.
   - *Kayıt düzeyinde ret:* rolün işleve yetkisi var ama kayda yoksa (örneğin Satış'ın başkasının teklifi) yanıt "bulunamadı"dır.
     Bu ilke burada yazılır; uygulandığı ilk yer Teklif spec'idir.
   - Oturumu olmayan istek, önceki gibi "oturum yok" yanıtı alır (spec 0002). Sıra: oturum → rol yetkisi → kurum.
5. **Ret kaydı.** Şu denemeler olay kaydına yazılır:
   - işlev düzeyinde her ret,
   - tek bir kaydı isteyip "bulunamadı" alan her istek (başka kurumun kaydı ya da var olmayan kayıt).

   Kayıtta zaman, kurum, kullanıcı, rol, denenen işlev, istenen kaydın kimliği (varsa) ve IP bulunur.
   Kişisel veri (ad, e-posta) ve istenen kaydın içeriği yazılmaz. Kayıt yalnız eklenir (BR-21).
6. **Ayarlar → Kullanıcılar.** Sahip, kurumunun kullanıcılarını görür.
   - Liste: ad soyad, e-posta, rol. Sıra: rol (Sahip, Satış, Finans, Görüntüleyici), sonra ad (Türkçe alfabe).
   - Bir kullanıcıya tıklanınca ayrıntısı açılır: ad soyad, e-posta, rol, kurum.
   - Başka kurumun ya da var olmayan bir kullanıcının ayrıntısı "Kullanıcı bulunamadı" gösterir.
   - Kurumda her zaman en az bir sahip bulunduğu için liste boş olamaz; boş durum yoktur.
   - Sahip dışındaki roller ne listeyi ne ayrıntıyı görür.
7. **Menü role göre süzülür.** Kullanıcı yalnız rolünün erişebildiği menü öğelerini görür.
   - Sahip: Karne, Teklif Hattı, İşler ve Gelir, Giderler, Hedefler, Ayarlar.
   - Satış: Karne, Teklif Hattı, İşler ve Gelir.
   - Finans: Karne, Teklif Hattı, İşler ve Gelir, Giderler.
   - Görüntüleyici: Karne.
   - Henüz yapılmamış öğeler önceki gibi "Yakında" olarak görünür, ama yalnız yetkili rollere.
   - Yetkisi olmayan bir sayfanın adresini elle açan kullanıcı "Bu sayfayı görme yetkiniz yok" ekranını ve Karne'ye dönüş bağlantısını görür.
8. **Rol oturumdan gelir; değişiklik en geç 15 dakikada etkili olur.** Rol, sunucunun doğruladığı oturumdan okunur (spec 0002).
   Bir kullanıcının rolü değişirse yeni rol, oturumun bir sonraki tazelenmesinde geçerli olur; yani en geç 15 dakika içinde.
   Bu bilinçli bir sınırdır. Anında etki gerekiyorsa rol değiştiren işlev (kullanıcı yönetimi spec'i) oturumu kapatır.
9. **Karne.** Karne bütün rollere okumaya açık kalır ve yalnız oturumun kurumunu gösterir (değişiklik yok).

## User experience
- **Flow:**
  - Sahip menüde "Ayarlar"a tıklar → Kullanıcılar listesi açılır.
  - Bir adı seçer → kullanıcının ayrıntısı açılır. "← Kullanıcılar" listeye döndürür.
  - Diğer roller menüde "Ayarlar"ı görmez. Adresi elle açarlarsa "yetki yok" ekranını görür, "Karne'ye dön" ile Karne'ye döner.
- **States (Kullanıcılar listesi):**
  - *liste:* "Kullanıcılar" başlığı, "<Kurum> kurumunun kullanıcıları. Davet ve rol değişikliği yakında." alt başlığı ve "N kullanıcı" açıklamalı tablo.
  - *yükleniyor:* tablo satırlarının yerinde iskelet çizgiler.
  - *hata:* "Kullanıcılar yüklenemedi" kutusu, "Bağlantıda bir sorun oluştu. Birazdan tekrar deneyin." ve "Tekrar dene" düğmesi.
  - *boş:* yok (Requirement 6).
- **States (kullanıcı ayrıntısı):**
  - *ayrıntı:* ad başlıkta; e-posta, rol, kurum.
  - *bulunamadı:* "Kullanıcı bulunamadı" ve "Aradığınız kullanıcı yok ya da kaldırılmış."
  - *yükleniyor* ve *hata:* listeyle aynı kalıp.
- **States (her korunan sayfa):**
  - *yetki yok:* "Bu sayfayı görme yetkiniz yok" başlığı, "Rolünüz bu sayfaya erişim vermiyor. Erişim gerekiyorsa kurumunuzun sahibiyle görüşün." ve "Karne'ye dön" bağlantısı.
- **States (menü):** Requirement 7'deki role göre süzülmüş liste, masaüstünde yan çubukta, telefonda "Menüyü aç" altında.
- **Design reference:** Claude artifact "Şirket Karnesi — Giriş, boş Karne ve Kullanıcılar mockup (spec 0001/0002/0003)",
  https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1797816814-dd28` (2026-12-21).
  Bu spec için artboard: "Ayarlar — Kullanıcılar (spec 0003)".
  - Tweaks › role: menünün role göre süzülmesi; Sahip dışındaki rollerde "yetki yok" durumu.
  - Tweaks › state: liste / yükleniyor / hata / ayrıntı / bulunamadı.
- **Accessibility:**
  - Tablonun açıklaması (caption) ve sütun başlıkları (`th scope="col"`) vardır. Adlar bağlantıdır, klavyeyle açılır.
  - "Yetki yok" ve "bulunamadı" ekranlarında başlık bir `h1`'dir. Hata kutusu `role="alert"` ile duyurulur.
  - Dokunma hedefleri en az 44 px, kontrast en az 4.5:1.
  - 390 px genişlikte sayfa yatay kaymaz; tablo kendi kutusu içinde kayar.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu; Kimlik doğrulama ve RBAC — `docs/domain.md`, Sensitive areas 1 ve 2.
  - Plan onayı ve triage insandadır.
  - Bu alandaki hiçbir kriter ship'te başka bir spec'e taşınamaz.
- Numara 0003, spec 0002'nin bölünmesinde rezerve edildi (`spec/0003`).
- Split: önerildi, 0003 → "Kurum sınırı ve rol yetkileri" + "Ayarlar → Kullanıcılar"; tek tutuldu — aslidurucan, 2026-12-21. Gerekçe: ekran, mekanizmanın görünür kanıtıdır; tek başına anlamı yoktur.
- Olay kaydına "bulunamadı" alan her tek kayıt isteği yazılır; kimliğin başka kurumda var olup olmadığı yazım anında aranmaz (kurum sınırını atlayan sorgu yalnız kimlik modülündedir). İnceleme kimlikten yapılır.
- Kabul edilen risk: bir kullanıcı art arda "bulunamadı" istekleriyle olay kaydını büyütebilir. Kurum başına en çok 10 kullanıcı vardır; iç API adil kullanım limiti kendi spec'inde gelir.
- Matrise eklenen "Ayarlar / Kullanıcılar" sütunu, `docs/security.md` RBAC matrisine bu spec'le girer (izin listesine eklenen hücre kendi spec'ini ister).
- Rol değişikliğinin en geç 15 dakikada etkili olması bilinçli bir sınırdır (Requirement 8).
- Kapsam dışı:
  - Kullanıcı daveti, rol değiştirme, devre dışı bırakma, kurum ayarları.
  - Teklif, İş, Gider, Hedef işlevleri; Satış'ın "kendi teklifleri" kuralının uygulanması (Teklif spec'i).
  - Olay kaydını okuma ekranı.
  - Veritabanı rolünün olay kaydı korumasını kaldırabilmesi (B-10).
  - İç API adil kullanım limiti.
- Bu spec'te kapanan backlog: B-11 (`Ports.cs` özet satırı), dosyaya dokunulduğu için.
- Saat yalnız sunucu saatinden okunur; rol değişikliği sahte saatle test edilir.

## Acceptance criteria
- [ ] AC-1 — Kullanıcılar listesi:
  - "Boreas Mühendislik" sahibi Ayarlar'da kendi kurumunun 4 kullanıcısını ad, e-posta ve rolle, Requirement 6'daki sırayla görür.
  - "Kuzey Enerji" sahibi yalnız Kuzey'in 4 kullanıcısını görür; hiçbir yanıtta Boreas'a ait ad, e-posta ya da kimlik yoktur.
- [ ] AC-2 — Kullanıcı ayrıntısı: Sahip, kendi kurumundaki bir kullanıcının ayrıntısını açar; ad, e-posta, rol ve kurum görünür.
- [ ] AC-3 — Başka kurumun kaydı "bulunamadı"dır:
  - Boreas sahibi, Kuzey'deki bir kullanıcının kimliğiyle ayrıntı istediğinde 404 alır.
  - Bu yanıtın durumu, gövdesi ve başlıkları, hiç var olmayan bir kimlikle ve biçimi bozuk bir kimlikle alınan yanıtlarla aynıdır.
  - Ekranda "Kullanıcı bulunamadı" görünür.
- [ ] AC-4 — İşlev düzeyinde ret:
  - Satış, Finans ve Görüntüleyici, Kullanıcılar listesini ve ayrıntısını istediğinde 403 alır.
  - Ayrıntı isteğinde 403; kimlik kendi kurumunda, başka kurumda ya da hiç yoksa aynıdır.
  - Ekranda "Bu sayfayı görme yetkiniz yok" ve "Karne'ye dön" görünür.
  - Oturumsuz istek önceki gibi 401 alır.
- [ ] AC-5 — Yetki matrisi bir izin listesidir:
  - Bir test, uygulamadaki her işlevi 4 rolle dener ve sonucun matrisle bire bir aynı olduğunu doğrular (Karne: dört rol; Kullanıcılar: yalnız Sahip).
  - İzni tanımlanmamış bir işlev eklendiğinde bu test kırmızıya düşer; hiçbir rol o işlevi kullanamaz.
- [ ] AC-6 — Kurum sınırı otomatiktir:
  - Bir test, kurum koşulu yazılmamış bir iş kaydı sorgusunun yalnız oturumun kurumunun kayıtlarını döndürdüğünü doğrular.
  - Kurum bağlamı olmadan çalışan bir iş kaydı sorgusu hata verir; kayıt döndürmez.
  - Mimari testleri doğrular: kurum sınırını atlayan sorgular yalnız kimlik ve kurum modülündedir; kuruma bağlı olmayan iş kaydı yoktur.
- [ ] AC-7 — Ret kaydı:
  - Her işlev düzeyinde ret ve her "bulunamadı" alan tek kayıt isteği olay kaydına yazılır.
  - Kayıtta zaman, kurum, kullanıcı, rol, denenen işlev, istenen kaydın kimliği ve IP vardır.
  - Kayıtta ad, e-posta ya da istenen kaydın içeriği yoktur.
- [ ] AC-8 — Menü role göre süzülür:
  - Her rol Requirement 7'deki öğeleri görür, fazlasını görmez; Görüntüleyici yalnız Karne'yi görür.
  - Bu, masaüstü yan çubukta ve telefonda "Menüyü aç" altında aynıdır.
- [ ] AC-9 — Rol değişikliği: bir kullanıcının rolü (test, veritabanında) değiştiğinde, oturumu tazelenene kadar eski rolle, tazelendikten sonra yeni rolle yanıt alır.
  Sahte saatle 15 dakikalık sınırın bir an öncesi ve sonrası doğrulanır.
- [ ] AC-10 — Kullanıcılar ekranının durumları:
  - Yüklenirken iskelet satırlar görünür.
  - Hata olursa "Kullanıcılar yüklenemedi" ve "Tekrar dene" görünür; "Tekrar dene" listeyi yeniden ister.
  - Ayrıntıdan "← Kullanıcılar" listeye döner.
- [ ] AC-11 — Erişilebilirlik:
  - Tablonun açıklaması ve sütun başlıkları vardır; adlar klavyeyle açılır.
  - "Yetki yok" ve "bulunamadı" ekranlarının başlığı `h1`'dir; hata kutusu `role="alert"` ile duyurulur.
  - 390 px genişlikte sayfa yatay kaymaz.
- [ ] AC-12 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir.
  - Her test adımı sıfırdan fazla test koşturur.
  - `Residue: clean (fast + full)`.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (onaydan sonra) |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 7 / 2 / 1 (review 1–2 ve VERIFY; ertelenen B-12) |
| Regressions introduced | 1, ship öncesi düzeltildi (L-2: Karne bağlantısında Ctrl/Cmd + tıklama) |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
