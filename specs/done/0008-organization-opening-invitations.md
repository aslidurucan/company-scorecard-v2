# Spec 0008 — Kurum açma ve davet

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: done

## Intent
Bugün kurumlar ve kullanıcılar yalnız geliştirme verisiyle oluşuyor; gerçek bir şirket ürünü kullanmaya başlayamıyor.
Bu iş, pilot şirketin kurumunu ürünün işletmecisinin açmasını ve kurumun sahibinin ekibini kendisinin davet etmesini sağlar.

Başarının ölçüsü:
- Yeni bir şirket, veritabanına elle dokunulmadan ilk girişini yapar ve ekibini içeri alır.
- Davet bağlantısı tek kişilik, süreli ve tek kullanımlıktır; sızan ya da eskiyen bağlantı işe yaramaz.
- Kimse başka kurumun kullanıcısını ya da davetini göremez, değiştiremez.

Bilinçli olarak yapılmayanlar: herkese açık kayıt, e-posta gönderimi, rol değiştirme ve devre dışı bırakma (spec 0009), kurum ayarları, bir kişinin birden çok kurumda olması.

## Requirements
1. **Kurum açma.** Ürünün işletmecisi, sunucuda çalıştırdığı bir yönetici komutuyla kurum açar. Uygulamanın ekranlarından kurum açılamaz.
   - Girdi: kurum adı, ilk sahibin adı ve e-postası. Kurum ve ilk sahibin daveti birlikte oluşur; biri olmazsa hiçbiri oluşmaz.
   - Komut, ilk sahibin davet bağlantısını bir kez gösterir. Parola istemez, göstermez.
   - Geçersiz girdide ya da e-posta zaten bir kullanıcıya aitse kurum açılmaz; komut nedenini yazar ve başarısız biter.
   - Aynı adla ikinci bir kurum açılabilir; komut bunu uyarı olarak yazar.
   - İlk sahip daveti kabul etmeden süre dolarsa ya da bağlantı kaybolursa işletmeci komutla yeni bağlantı üretir; eskisi geçersiz olur.
   - Komut üretimde de çalışır.
2. **Davet.** Sahip; ad soyad, e-posta ve rol girerek kendi kurumuna kişi davet eder. Dört rol de seçilebilir.
   - Ad soyad ve kurum adı, baştaki ve sondaki boşluklar atıldıktan sonra 1–200 karakterdir. E-posta girişteki kurala göre karşılaştırılır (büyük/küçük harf fark etmez).
   - Davet oluşunca bağlantı Sahip'e bir kez gösterilir; kişiye Sahip iletir. Ürün e-posta göndermez.
   - Davet edilen kişi daveti kabul edene kadar giriş yapamaz; listede "Davet edildi" görünür.
   - Kurumda zaten kullanıcı olan ya da bekleyen daveti (süresi dolmuş olan dahil) bulunan e-posta reddedilir ve nedeni söylenir.
   - E-posta başka bir kurumda kullanılıyorsa davet normal oluşur; Sahip'e bu konuda bilgi verilmez.
3. **Daveti kabul etme.** Kişi bağlantıyı açar, kurum adını, kendi adını, e-postasını ve rolünü görür, parolasını belirler ve hesabı etkinleşir. Ardından giriş ekranından girer.
   - Parola 12–128 karakterdir ve iki kez yazılır.
   - Davet 7 gün geçerlidir; sürenin dolduğu an artık geçersizdir.
   - Bağlantı tahmin edilemez, tek kişiye bağlıdır ve bir kez kullanılır. Bağlantının kendisi sistemde ve loglarda okunur biçimde saklanmaz.
   - Süresi dolmuş, kullanılmış, iptal edilmiş, yenilenmiş ya da hiç var olmamış bağlantı aynı yanıtı alır; hangisi olduğu anlaşılmaz.
   - E-posta o sırada başka bir kurumun kullanıcısına aitse hesap oluşmaz; kişi genel "Bu davet kullanılamıyor" mesajını görür ve olay kaydına düşer. Aynı e-postaya iki kurum davet gönderdiyse ilk kabul edilen geçerlidir.
   - Aynı davet için aynı anda gelen iki kabulden, ya da kabul ile iptal/yenilemeden, yalnız biri başarılı olur.
   - Bağlantı deneme-yanılmasına karşı IP başına sınır vardır: dakikada 10 deneme, aşımda "Çok fazla deneme".
4. **Daveti yenileme ve iptal.** Sahip, kabul edilmemiş daveti yenileyebilir ya da iptal edebilir.
   - Yenileme yeni bağlantı üretir ve bir kez gösterir, 7 günü baştan başlatır; eski bağlantı hemen geçersiz olur. Süresi dolmuş davet de yenilenebilir.
   - İptal edilen davet listeden çıkar; aynı e-posta yeniden davet edilebilir.
5. **Yetki ve kurum sınırı.** Davet işlevleri yalnız Sahip'e açıktır; diğer roller "yetki yok" alır.
   - Başka kurumun daveti, var olmayan ya da biçimi bozuk kimlikle aynı "bulunamadı" yanıtını alır ve değişmez (spec 0003).
   - Yetki matrisinde Sahip'in "Ayarlar / Kullanıcılar" hücresi "okuma"dan "okuma + yazma"ya döner. Diğer hücreler değişmez.
6. **Olay kaydı.** Kurum açma; davet oluşturma, yenileme, iptal ve kabul; kabulde reddedilen e-posta olay kaydına yazılır.
   - Kayıtta zaman, kurum, işlemi yapan (komutta: işletmeci) ve etkilenen davetin ya da kullanıcının kimliği bulunur. Ad, e-posta, parola ve bağlantı yazılmaz.
   - İşlem ve kaydı birlikte gerçekleşir; biri olmazsa diğeri de olmaz.

## User experience
- **Flow (Sahip):** Ayarlar → Kullanıcılar → "Kullanıcı davet et" → ad soyad, e-posta, rol → "Davet oluştur" → bağlantı görünür → "Bağlantıyı kopyala".
  Bekleyen davetin ayrıntısında "Bağlantıyı yenile" ve "Daveti iptal et" vardır; iptal onay ister. Yenileme, yeni bağlantıyı aynı "Davet hazır" görünümünde gösterir.
- **Flow (davet edilen):** bağlantı → davet ekranı → parola → "Hesabı etkinleştir" → "Hesabınız hazır" → "Giriş yap".
- **States (Kullanıcılar listesi):** spec 0003'teki durumlar korunur. Tabloya "Durum" sütunu gelir: Etkin, Davet edildi, Davet süresi doldu. Alt başlıktaki "Davet ve rol değişikliği yakında." cümlesi kalkar.
- **States (davet formu):** *form*; *alan hatası* (hata alanın yanında, girilenler korunur); *kaydediliyor* (düğme kapalı, ikinci davet oluşmaz); *bağlantı hatası* (girilenler korunur, yeniden denenir); *başarılı* (bağlantı, son geçerlilik zamanı ve "Bu bağlantı bir daha gösterilmez.").
- **States (davet ayrıntısı):** *davet ayrıntısı*, *süresi dolmuş davet*, *iptal onayı*; yükleniyor, hata ve bulunamadı spec 0003'teki gibidir. İşlem hatası davet formundaki kutuyla gösterilir.
- **States (davet ekranı):** *yükleniyor*, *form*, *alan hatası*, *etkinleştiriliyor*, *başarılı*, *geçersiz davet* ("Kurumunuzun sahibinden yeni bir bağlantı isteyin."), *kullanılamayan davet* ("Kurumunuzun sahibiyle görüşün."), *çok fazla deneme*, *bağlantı hatası*.
- **States (yetki yok):** Sahip dışındaki rollerde spec 0003'teki ekran.
- **Design reference:** https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1798374442-15a1` (2026-12-27).
  Artboard'lar: "Kullanıcı davet et — liste, form, davet ayrıntısı (spec 0008)" ve "Daveti kabul et (spec 0008)"; durumlar Tweaks › state altındadır.
- **Accessibility:**
  - Bütün işlemler klavyeyle yapılır. Alanların görünür etiketi vardır; hata mesajı alanına bağlıdır.
  - Onay açılınca odak onaya, kapanınca açan düğmeye döner. Sonuç ve hata ekran okuyucuya duyurulur.
  - Durum yalnız renkle anlatılmaz. Dokunma hedefleri en az 44 px, kontrast en az 4.5:1.
  - 390 px genişlikte sayfalar yatay kaymaz; tablo kendi kutusunda kayar.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu; Kimlik doğrulama ve RBAC — `docs/domain.md`, Sensitive areas 1 ve 2. Plan onayı ve triage insandadır; bu alandaki kriter ship'te taşınamaz.
- Split: önerildi, 0008 "Kurum açma ve davet" → 0009 "Rol ve erişim yönetimi" (numara rezerve, `spec/0009`). Kabul eden: aslidurucan, 2026-12-27.
- Belge çelişkisi: `docs/domain.md` ve `docs/security.md`, public teklif bağlantısını internete açık tek yüzey sayar. Davet kabulü ikinci oturumsuz yüzeydir; iki belge de bu işte güncellenir.
- Kabul edilen risk: davet bağlantısını kendisi deneyen bir Sahip, e-postanın başka bir kurumda kullanıldığını sezebilir. Her deneme bir davet ister ve olay kaydına düşer (aslidurucan, 2026-12-27).
- Kullanıcı sayısına sınır konmaz; 10 kullanıcı bir performans hedefidir.
- Kapsam dışı:
  - Rol değiştirme, devre dışı bırakma ve son sahibin korunması (spec 0009).
  - Parolasını unutan kullanıcı (B-22): pilottan önce ayrı bir spec. O zamana kadar üründe çözümü yoktur.
  - Davetin e-postayla gönderilmesi; kullanıcının ad, e-posta ya da parolasını değiştirmesi; kullanıcı silme ve KVKK silme talebi (B-4).
  - Kurum ayarları, kurum adını değiştirme, kurumu kapatma; işletmeci için yönetim ekranı.
  - Google/Microsoft ile giriş (v2).

## Acceptance criteria
- [x] AC-1 — Kurum açma:
  - Komut kurumu ve ilk sahibin davetini oluşturur; ilk sahip bağlantıyla parolasını belirler, girer ve yalnız kendi boş kurumunu görür.
  - Geçersiz girdide ya da kullanılan e-postada komut başarısız biter; kurum da davet de oluşmaz. Aynı adlı kurumda uyarı yazar ve açar.
  - Geliştirme ortamı dışında da çalışır. İlk davet için yeni bağlantı üretir; eskisi geçersiz olur.
- [x] AC-2 — Davet oluşturma:
  - Sahip dört rolün her biriyle davet oluşturur; kişi listede "Davet edildi" görünür ve kabulden önce giremez.
  - Boş ad, 201 karakterlik ad, bozuk e-posta ve tanınmayan rol reddedilir; 200 karakterlik ad kabul edilir.
  - Kurumda kullanıcı olan ya da bekleyen daveti bulunan e-posta, harf büyüklüğü farklı olsa da reddedilir.
- [x] AC-3 — Davet kabulü:
  - Kişi 12 ve 128 karakterlik parolayla etkinleşir ve davetteki rolle girer; 11 ve 129 karakter ile eşleşmeyen tekrar reddedilir.
  - Aynı anda gelen iki kabulden yalnız biri başarılı olur. Aynı anda gelen kabul ve iptalde ya hesap oluşur ya davet iptal olur, ikisi birden olmaz.
- [x] AC-4 — Geçersiz bağlantı:
  - Süresi dolmuş, kullanılmış, iptal edilmiş, yenilenmiş ve hiç var olmamış bağlantıların yanıtı aynıdır.
  - Sahte saatle, 7 günün bir an öncesi kabul edilir, tam 7. günün sonu reddedilir.
  - Aynı IP'den bir dakikadaki 11. deneme "Çok fazla deneme" alır.
- [x] AC-5 — Yenileme ve iptal: yenilenen davetin eski bağlantısı geçersiz, yenisi 7 gün geçerlidir; süresi dolmuş davet de yenilenir. İptal edilen davet listeden çıkar ve aynı e-posta yeniden davet edilir.
- [x] AC-6 — Başka kurumda kullanılan e-posta:
  - Davet yanıtı, hiçbir yerde kullanılmayan e-postanınkiyle aynı biçimdedir.
  - Kabulde hesap oluşmaz, "Bu davet kullanılamıyor" görünür, diğer kurumun kullanıcısı değişmez ve hiçbir yanıtta o kurumun adı ya da kaydı geçmez.
- [x] AC-7 — Yetki ve kurum sınırı:
  - Satış, Finans ve Görüntüleyici her davet işlevinde 403 alır; oturumsuz istek 401 alır.
  - Başka kurumun daveti üzerinde her işlev, var olmayan ve bozuk kimlikle aynı 404'ü alır; davet değişmez.
- [x] AC-8 — Olay kaydı: Requirement 6'daki her olay bir kez yazılır; ad, e-posta, parola ve bağlantı içermez. Kayıt yazılamazsa işlem de gerçekleşmez.
- [x] AC-9 — Gizli bilgiler: parola ve davet bağlantısı veritabanında ve uygulama loglarında düz metin olarak bulunmaz.
- [x] AC-10 — Ekran durumları: User experience'taki liste, davet formu, davet ayrıntısı, davet ekranı ve "yetki yok" durumlarının her biri görünür. Kaydederken çift tıklama tek davet oluşturur.
- [x] AC-11 — Erişilebilirlik: davet, yenileme, iptal ve kabul yalnız klavyeyle tamamlanır. Odak, etiket, duyuru ve 390 px kuralları sağlanır.
- [x] AC-12 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir; spec 0002 ve 0003'ün testleri zayıflatılmadan geçer.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (onaydan sonra) |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 7 / 1 / 1 (review 1–2; VERIFY 1 bulgusuz; ertelenen B-26) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
| Weighted token cost (`./scripts/tokens NNNN`) | 8.804.517 (ship anında; birleştirme sonrası ve hiçbir spec'e bağlanamayan kullanım hariç) |
