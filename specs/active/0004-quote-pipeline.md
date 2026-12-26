# Spec 0004 — Teklif Hattı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu, tekliflerini Excel ve e-posta yerine tek bir listede izler: hangi teklif, hangi müşteriye, kaç para, hangi durumda, kaç gündür açık.
Müşteri pazarlık ettikçe teklife yeni sürüm eklenir; eski sürümler silinmez. Şirket sahibi açık hattın toplamını tek bakışta görür.

Başarının ölçüsü:
- Şirketin tekliflerinin en az %80'i sistemdedir (`docs/domain.md`, v1 başarı ölçütleri).
- Bir teklifin her sürümü, tutarı ve tarihiyle sonradan da okunabilir.
- Satış sorumlusu başkasının teklifini, hiçbir kullanıcı başka kurumun teklifini göremez.

Bilinçli olarak yapılmayanlar:
- Teklifi sonuçlandırma (KAZANILDI, KAYBEDİLDİ, VAZGEÇİLDİ), kayıp nedeni ve kazanma oranı. Kazanılan teklif aynı işlemde bir İş açmak zorundadır (BR-6); İş modülü henüz yoktur. Bu yüzden o spec gelene kadar hiçbir teklif kapatılamaz.
- CRM özellikleri, PDF üretimi, müşteriye e-posta ya da onay bağlantısı.

## Requirements
1. **Teklif açma.** Sahip ve Satış yeni teklif açar. Teklif TASLAK durumunda ve R0 sürümüyle başlar.
   - Zorunlu alanlar: müşteri, başlık, tutar, geçerlilik tarihi. Kapsam notu isteğe bağlıdır.
   - Başlık en çok 200, kapsam notu en çok 2.000 karakterdir. Baştaki ve sondaki boşluklar atılır; yalnız boşluktan oluşan alan boş sayılır.
   - Tutar 0,01 ile 999.999.999,99 arasındadır, en çok iki ondalık taşır, KDV hariçtir. Türkçe biçimde yazılır: `1250000`, `1.250.000` ve `1.250.000,50` geçerlidir. `1250.50` gibi yanlış ayrılmış bir yazım reddedilir, tahmin edilmez.
   - Geçerlilik tarihi bugün ya da sonrasıdır.
   - Hatalı alan kaydedilmez; her hatalı alanın yanında ne yapılacağı yazar. Girilen değerler korunur.
2. **Teklif numarası.** Numara teklif ilk kez kaydedilince verilir: `TKF-YYYY-NNN` (BR-1).
   - YYYY, teklifin açıldığı yıldır. NNN kurum ve yıl başına 001'den artar; 999'dan sonra dört haneyle sürer.
   - Aynı anda açılan iki teklif aynı numarayı almaz. Numara sonradan değişmez.
3. **Müşteri.** Teklif formunda müşteri aranıp seçilir ya da yalnız unvanla yeni müşteri açılır.
   - Unvan 1–200 karakterdir ve kurum içinde tektir. Büyük/küçük harf (Türkçe kurallarla) ve fazla boşluk farkı yeni müşteri sayılmaz: "İnci Gıda" varken "inci  gıda" açılmaz, var olan müşteri kullanılır.
   - Arama, unvanın herhangi bir yerinde geçen metni Türkçe harf kurallarıyla bulur ve en çok 10 sonuç gösterir.
   - Yeni müşteri teklifle birlikte kaydedilir; teklif kaydedilmezse müşteri de açılmaz.
   - Sahip ve Satış kurumun bütün müşteri unvanlarını arayabilir. Başka kurumun müşterisi hiçbir sonuçta görünmez ve seçilemez.
4. **Kim ne görür, ne yapar.**
   - *Satış:* yalnız sorumlusu olduğu teklifleri görür ve yazar. Açtığı teklifin sorumlusu kendisidir.
   - *Sahip:* kurumun bütün tekliflerini görür ve yazar. Teklif açarken ve taslağı düzenlerken sorumluyu seçer; seçenekler kurumun Sahip ve Satış rolündeki kullanıcılarıdır, varsayılan kendisidir.
   - *Finans:* kurumun bütün tekliflerini görür, hiçbirini değiştiremez.
   - *Görüntüleyici:* Teklif Hattı'na erişemez.
   - Satış'ın başkasının teklifi için yaptığı her istek (okuma ya da yazma), var olmayan teklifle aynı "bulunamadı" yanıtını alır (spec 0003, Req 4). Başka kurumun teklifi de öyledir.
   - Yetkisiz ve "bulunamadı" denemeler olay kaydına yazılır (spec 0003, Req 5).
5. **Durumlar.** Bu spec'te üç durum ve şu geçişler vardır (BR-2):
   - TASLAK → GÖNDERİLDİ ve REVİZYONDA → GÖNDERİLDİ: "Gönderildi olarak işaretle".
   - GÖNDERİLDİ → REVİZYONDA: revizyon eklenince kendiliğinden.
   - Bunun dışındaki her geçiş reddedilir ve teklif değişmez.
   - İşaretlemek yalnız durumu değiştirir; müşteriye bir şey gönderilmez ve ekran bunu söyler.
   - Geçerlilik tarihi geçmiş bir teklif gönderildi olarak işaretlenemez; önce tarih güncellenir (taslakta düzenleyerek, REVİZYONDA iken yeni revizyonla).
6. **Taslağı düzenleme.** Teklif TASLAK iken müşteri, başlık, tutar, geçerlilik, kapsam notu ve (Sahip için) sorumlu değiştirilebilir; sürüm R0 kalır.
   - İlk kez gönderildikten sonra R0 donar; başlık, müşteri ve sorumlu da artık değişmez.
   - Bu, BR-3'ün taslak için istisnasıdır ve `docs/domain.md`'ye bu spec'le yazılır.
7. **Revizyon.** GÖNDERİLDİ ya da REVİZYONDA durumundaki teklife yeni sürüm eklenir.
   - Sürüm yeni tutarı, geçerlilik tarihini ve "Bu sürümde ne değişti?" notunu taşır. Üçü de zorunludur; sınırlar Requirement 1 ile aynıdır. Tutar öncekiyle aynı olabilir.
   - Numara her seferinde bir artar (R1, R2, …). Eski sürümler değişmez ve silinmez. Teklifin geçerli tutarı ve geçerliliği son sürümünkidir (BR-3).
   - TASLAK teklife revizyon eklenmez.
8. **Liste.** Teklif Hattı, kullanıcının görebildiği açık teklifleri (TASLAK, GÖNDERİLDİ, REVİZYONDA) gösterir.
   - Her satırda başlık, numara ve son sürüm, müşteri, tutar, durum, yaş vardır; Sahip ve Finans sorumluyu da görür.
   - Sıra: en yeni açılan önce. Bir seferde 50 teklif gelir; "Daha fazla göster" sonrakileri ekler.
   - Durum filtresi herkeste, sorumlu filtresi Sahip ve Finans'ta vardır. İkisi birlikte uygulanır.
   - Başlıkta açık hattın toplamı ve teklif sayısı yazar: kullanıcının görebildiği bütün açık tekliflerin son sürüm tutarlarının toplamı. Filtre ve "Daha fazla göster" bu toplamı değiştirmez; filtreye uyan sayı tablonun açıklamasında yazar.
9. **Yaş ve süre.** Yaş, teklifin açıldığı günden bugüne kadar geçen takvim günü sayısıdır; revizyon ve gönderme onu sıfırlamaz.
   - Aynı gün açılan teklif "bugün" yazar, sonrakiler "N g".
   - Geçerlilik tarihi dünde ya da öncesindeyse teklif "Süresi doldu" etiketi alır; durumu değişmez ve açık kalır. Geçerliliğin son günü hâlâ geçerlidir.
   - "Bugün", yıl ve gün hesabı sunucu saatiyle ve Europe/Istanbul'a göre yapılır.
10. **Ayrıntı.** Bir teklif seçilince listenin yanında ayrıntısı ve bütün sürümleri (numara, tutar, not, tarih, geçerlilik) görünür. Her teklifin kendi adresi vardır; adres doğrudan açılabilir.
11. **Eşzamanlı değişiklik.** İki kişi aynı teklifi aynı anda değiştirirse ilk kayıt geçerlidir. İkincisi "Teklif bu arada değişti" uyarısını alır ve hiçbir değişikliği kaydedilmez.
12. **İz.** Teklif açılışı, taslak düzenlemesi, durum geçişi ve revizyon olay kaydına yazılır: zaman, kurum, kullanıcı, teklif kimliği ve olayın türü (geçişte eski ve yeni durum, revizyonda sürüm numarası).
    - Müşteri unvanı, başlık, not ve tutar olay kaydına girmez. Değişiklik ile kaydı birlikte yazılır; biri olmazsa diğeri de olmaz.
13. **Para.** Tutarlar kuruma ait tek para biriminde, v1'de Türk lirası (₺) olarak gösterilir. Bin ayracı vardır; kuruş yalnız sıfırdan farklıysa yazılır (`₺395.000`, `₺395.000,50`). Toplam kuruşu kuruşuna doğrudur.
14. **Karne kartı.** Karne'deki "AÇIK TEKLİF HATTI" kartı "Henüz teklif yok" yerine "Yakında" yazar; teklif varken yanlış bilgi vermez. Gerçek toplam Karne verisini getiren spec'te gelir.

## User experience
- **Flow:**
  - Menüde "Teklif Hattı" → liste. "+ Yeni teklif" → form → "Taslağı kaydet" → listede yeni teklif seçili açılır.
  - Teklif seçilir → ayrıntı ve revizyon geçmişi → "Gönderildi olarak işaretle".
  - Müşteri dönüş yapınca "Revizyon ekle" → tutar, geçerlilik, not → "Revizyonu kaydet" → REVİZYONDA → yeniden "Gönderildi olarak işaretle".
- **States (Teklif Hattı):**
  - *liste:* toplam başlığı, filtreler, tablo; seçim yokken yanda "Ayrıntısını ve revizyon geçmişini görmek için bir teklif seçin."
  - *seçili teklif:* ayrıntı, duruma göre düğmeler (TASLAK: Düzenle, Gönderildi olarak işaretle · GÖNDERİLDİ: Revizyon ekle · REVİZYONDA: Revizyon ekle, Gönderildi olarak işaretle) ve revizyon geçmişi. Finans düğme görmez.
  - *revizyon formu:* ayrıntının altında; "Vazgeç" formu kapatır.
  - *boş:* "Henüz teklif yok"; yazabilen rol için "+ Yeni teklif".
  - *filtre sonucu boş:* "Bu filtreye uyan açık teklif yok." ve "Filtreyi temizle".
  - *yükleniyor:* iskelet satırlar.
  - *hata:* "Teklifler yüklenemedi" ve "Tekrar dene".
  - *bulunamadı:* "Teklif bulunamadı" ve "Aradığınız teklif yok ya da erişiminiz dışında."; liste kullanılmaya devam eder.
  - *çakışma:* "Teklif bu arada değişti. Değişikliğiniz kaydedilmedi; güncel hali yükleyip tekrar deneyin." ve "Güncel hali yükle".
  - *yetki yok:* spec 0003'teki ekran (Görüntüleyici; Finans form adresini açarsa).
- **States (teklif formu: yeni ve taslak düzenleme):**
  - *boş form*, *müşteri arama* (sonuçlar ve "… adıyla yeni müşteri ekle"), *hatalı alanlar*.
  - *kaydediliyor:* düğme kapalıdır, ikinci tıklama ikinci teklif açmaz.
  - *kaydedilemedi:* "Teklif kaydedilemedi. Yazdıklarınız duruyor; birazdan tekrar deneyin."
- **Design reference:** Claude artifact "Şirket Karnesi" mockup tuvali, https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1798187886-ad39` (2026-12-25).
  Artboard'lar: "Teklif Hattı (spec 0004)" ve "Teklif formu — yeni ve taslak düzenleme (spec 0004)". Tweaks › role ve state bütün durumları gösterir. Kaynak: brief, Ekran 2.
- **Accessibility:**
  - Bütün akış klavyeyle yapılır; müşteri araması ok tuşları, Enter ve Esc ile çalışır.
  - Her alanın etiketi vardır; hata metni alana bağlıdır ve odak ilk hatalı alana gider. Kaydetme hatası ve çakışma `role="alert"` ile duyurulur.
  - Tablonun açıklaması ve sütun başlıkları vardır. Durum yalnız renkle değil, metinle de anlatılır.
  - Dokunma hedefleri en az 44 px, kontrast en az 4.5:1. 390 px genişlikte sayfa yatay kaymaz; tablo kendi kutusunda kayar, ayrıntı listenin altına iner.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu; Kimlik doğrulama ve RBAC — `docs/domain.md`, Sensitive areas 1 ve 2. Plan onayı ve triage insandadır; hiçbir kriter ship'te başka spec'e taşınamaz.
- Ölçek: kurum başına yılda 2.000 teklif, 10 kullanıcı. Liste önbelleğe alınmaz (`docs/domain.md`, Teklif Hattı).
- Split: proposed (iki dilim): 0004 → "Teklif açma ve liste" + "Gönderme ve revizyon"; kept as one — aslidurucan, 2026-12-25. Gerekçe: gönderilemeyen teklif tek başına işe yaramaz, iki dilim aynı ekranı ve aynı yetki kuralını paylaşır.
- Matris hücreleri değişmez: Teklif sütunu `docs/security.md`'de zaten böyledir; bu spec onu ilk kez uygular.
- Kapsam dışı:
  - Sonuçlandırma, kayıp nedeni, kazanma oranı, "Dönem" filtresi ve İş açılışı (sonraki spec).
  - Teklif ya da müşteri silme; yanlış açılan taslak düzenlenir ya da sonraki spec'te VAZGEÇİLDİ olur.
  - Gönderilmiş teklifin sorumlusunu, müşterisini ya da başlığını değiştirme.
  - Müşteri ekranı, unvan düzeltme, iletişim bilgisi, etiketler.
  - Public onay bağlantısı, Excel içe aktarımı, kurum para birimi ve saat dilimi ayarları.

## Acceptance criteria
- [ ] AC-1 — Teklif açma: Satış geçerli alanlarla teklif açar; teklif TASLAK, R0 ve sorumlusu kendisi olarak listede seçili görünür. Kaydederken düğme kapalıdır; art arda iki tıklama tek teklif açar.
- [ ] AC-2 — Alan sınırları: boş müşteri, boş ya da 201 karakter başlık, 2.001 karakter not, 0, eksi, 1.000.000.000 ve `1250.50` tutar, dünkü geçerlilik reddedilir ve hiçbir şey kaydedilmez. 200 karakter başlık, 0,01 ve 999.999.999,99 tutar ile bugünkü geçerlilik kabul edilir. Hata alanın yanında yazar, girilenler korunur.
- [ ] AC-3 — Numara: bir kurumun yıldaki ilk teklifi `TKF-YYYY-001` olur; iki kurumun sayaçları ayrıdır; Europe/Istanbul'da yıl dönünce sayaç yeniden başlar; aynı anda açılan 10 teklif 10 farklı numara alır.
- [ ] AC-4 — Müşteri: "İnci Gıda" varken "inci  gıda" ile açılan teklif var olan müşteriye bağlanır, aynı anda gelen iki istekte de tek müşteri oluşur. Arama Türkçe harflerle çalışır ve en çok 10 sonuç verir. Kaydedilemeyen teklif müşteri bırakmaz.
- [ ] AC-5 — Kurum sınırı: başka kurumun teklifi ve müşterisi listede, toplamda, aramada ve filtrelerde görünmez. Kimliğiyle okuma, düzenleme, gönderme ve revizyon, var olmayan teklifle bire bir aynı 404 yanıtını alır; başka kurumun müşterisiyle ya da kullanıcısıyla teklif açılamaz.
- [ ] AC-6 — Rol ve sahiplik: dört rolün her okuma ve yazma işlemi Requirement 4 ile bire bir aynıdır.
  - Satış başkasının teklifinde 404 alır; sorumlu olarak başkasını gönderirse istek reddedilir.
  - Finans okur, yazma isteği 403 alır; Görüntüleyici her istekte 403 alır.
  - Sahip sorumlu olarak yalnız kendi kurumunun Sahip ve Satış kullanıcılarını seçebilir.
  - Ret ve "bulunamadı" denemeleri olay kaydına düşer.
- [ ] AC-7 — Durumlar: Requirement 5'teki üç geçiş çalışır; diğer bütün geçiş denemeleri reddedilir ve teklif değişmez. Geçerliliği dün biten teklif gönderildi olarak işaretlenemez, bugün biten işaretlenir.
- [ ] AC-8 — Taslak: TASLAK teklifin alanları değişir ve sürüm R0 kalır. Gönderildikten sonra aynı istek reddedilir ve hiçbir alan değişmez.
- [ ] AC-9 — Revizyon: gönderilmiş teklife eklenen sürüm R1 olur, durum REVİZYONDA'ya geçer, geçerli tutar R1'inkidir; ikinci revizyon R2 olur. R0 ve R1'in tutarı, notu ve tarihi aynen kalır. Notsuz revizyon ve taslağa revizyon reddedilir.
- [ ] AC-10 — Liste ve toplam: satırlar Requirement 8'deki alanlarla ve sırayla görünür.
  - Toplam, kullanıcının gördüğü açık tekliflerin son sürüm tutarlarının kuruşu kuruşuna toplamıdır; Satış'ta yalnız kendi teklifleri sayılır.
  - 51 teklifte 50'si görünür, "Daha fazla göster" 51.'yi ekler; toplam ve sayı 51'i kapsar.
  - Durum ve sorumlu filtresi birlikte çalışır ve toplamı değiştirmez.
- [ ] AC-11 — Yaş ve süre: sahte saatle, Europe/Istanbul gece yarısının bir an öncesi ve sonrası için yaş ve "Süresi doldu" doğrulanır; revizyon yaşı değiştirmez.
- [ ] AC-12 — Eşzamanlılık: aynı teklifin eski haline dayanan ikinci değişiklik (düzenleme, gönderme, revizyon) reddedilir, hiçbir şey yazmaz ve ekranda çakışma uyarısı çıkar; "Güncel hali yükle" son hali getirir.
- [ ] AC-13 — İz: açılış, düzenleme, geçiş ve revizyon olay kaydında Requirement 12'deki alanlarla bulunur; unvan, başlık, not ve tutar bulunmaz. Kayıt yazılamazsa değişiklik de yazılmaz.
- [ ] AC-14 — Ekran durumları: User experience'taki her durum (liste, seçili teklif, revizyon formu, boş, filtre sonucu boş, yükleniyor, hata, bulunamadı, çakışma, yetki yok; formda müşteri arama, hatalı alanlar, kaydediliyor, kaydedilemedi) metinleri ve düğmeleriyle görünür. Teklif adresi doğrudan açılır. Menüde "Teklif Hattı" artık bağlantıdır. Karne kartı "Yakında" yazar.
- [ ] AC-15 — Erişilebilirlik: teklif açma, gönderme ve revizyon yalnız klavyeyle tamamlanır; odak ilk hatalı alana gider; hata ve çakışma duyurulur; tablonun açıklaması ve başlıkları vardır; 390 px genişlikte sayfa yatay kaymaz.
- [ ] AC-16 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir; her test adımı sıfırdan fazla test koşturur; residue temizdir (fast + full).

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
| Fix rounds | 3 (fix-2 yalnız belge) |
| Review findings: real / noise / deferred | 10 / 3 / 3 (review 1–3 ve VERIFY 1–2; ertelenen B-14, B-15) |
| Regressions introduced | 0 bilinen (VERIFY M-1, spec 0001 kodundan; ship öncesi düzeltildi) |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
