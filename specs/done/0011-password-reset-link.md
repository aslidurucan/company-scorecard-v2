# Spec 0011 — Parola yenileme bağlantısı

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Self-critique: done

## Intent
Parolasını unutan kullanıcı bugün hesabına dönemiyor: üründe bir yolu yok, e-postası yeniden davet de edilemiyor (B-22).
Bu iş, Sahip'in kurumundaki etkin bir kullanıcı için tek kullanımlık, süreli bir bağlantı üretip kişiye elle iletmesini sağlar; kişi yeni parolasını kendisi belirler. Kurumun tek Sahip'i için bağlantıyı işletmeci sunucuda komutla üretir.

Başarının ölçüsü:
- Kişi, veritabanına elle dokunulmadan hesabına döner.
- Sızan ya da eskiyen bağlantı işe yaramaz; parola yenilenince eski parola ve açık oturumlar hemen biter.
- Kimse başka kurumun kullanıcısı için bağlantı üretemez.

Bilinçli olarak yapılmayanlar: e-posta gönderimi, kişinin kendi başına parola sıfırlaması, oturum açıkken parola değiştirme.

## Requirements
1. **Bağlantı üretme (Sahip).** Sahip, kurumundaki başka bir etkin kullanıcı için parola yenileme bağlantısı üretir; bu kişi başka bir Sahip de olabilir.
   - Kendisi için ve devre dışı kullanıcı için üretemez.
   - Bağlantı Sahip'e bir kez gösterilir, kişiye Sahip iletir. Ürün e-posta göndermez.
   - Bağlantı üretmek eski parolayı ve açık oturumları etkilemez.
   - Bekleyen bağlantı varken Sahip'ler kullanıcının ayrıntısında bunu ve son geçerlilik zamanını görür; bağlantının kendisini göremez. Süresi dolan ya da kullanılan bağlantı görünmez.
   - İşlemi yapanın etkin Sahip olduğu, üretim anında yeniden denetlenir.
   - Kullanıcı ya da bekleyen bağlantısı, Sahip'in ekranda gördüğünden sonra değişmişse bağlantı üretilmez; güncel durum gösterilir.
2. **Bağlantı üretme (işletmeci).** İşletmeci, sunucuda çalıştırdığı komuta Sahip'in e-postasını verir ve bağlantıyı bir kez görür.
   - Komut yalnız bu kişi etkin Sahip'se ve kurumda başka etkin Sahip yoksa bağlantı üretir. Kabul edilmemiş Sahip daveti, Sahip sayılmaz.
   - Diğer her durumda hiçbir şey değişmez; komut nedenini yazar ve başarısız biter.
   - Parola istemez, göstermez. Üretimde de çalışır.
3. **Bağlantının ömrü.** Bağlantı 24 saat geçerlidir; sürenin dolduğu an artık geçersizdir. Bir kez kullanılır.
   - Kişi başına tek geçerli bağlantı vardır; yenisi üretilince eskisi hemen geçersiz olur.
   - Kişinin rolü değişince ya da kişi devre dışı kalınca bağlantısı aynı işlemde iptal olur; yeniden etkinleştirme onu geri getirmez.
   - Bir Sahip başka role geçince ya da devre dışı kalınca, onun ürettiği bekleyen bağlantılar aynı işlemde iptal olur; aynı anda ürettiği de geçerli kalmaz. İşletmecinin ve başka Sahip'in ürettikleri etkilenmez.
   - Kişinin eski parolasıyla giriş yapması bağlantıyı geçersiz kılmaz.
   - Bağlantı tahmin edilemez, tek kişiye bağlıdır; sistemde ve loglarda okunur biçimde saklanmaz.
4. **Parolayı yenileme.** Kişi bağlantıyı açar; adını, e-postasını ve kurumunu görür, yeni parolasını iki kez yazar ve kaydeder.
   - Parola 12–128 karakterdir. Eski parolayla aynı olması engellenmez.
   - Kayıtla birlikte eski parola geçersiz olur, kişinin bütün oturumları kapanır, hatalı denemelerden gelen hesap kilidi ve sayacı kalkar, bağlantı tükenir. Kişi giriş ekranından girer; rolü ve kayıtları değişmez.
   - Aynı anda eski parolayla yapılan giriş ya da oturum tazeleme, açık oturum bırakmaz.
   - Oturumların kapatıldığı ya da kilidin kaldırıldığı doğrulanamazsa işlem başarısızdır: eski parola geçerli kalır, bağlantı yeniden denenebilir. Kişinin oturumu yine de kapanmış olabilir.
   - Süresi dolmuş, kullanılmış, yenilenmiş, iptal edilmiş ya da hiç var olmamış bağlantı aynı yanıtı alır; hangisi olduğu anlaşılmaz.
   - Aynı bağlantı için aynı anda gelen iki kayıttan yalnız biri başarılı olur. Kayıt ile yenisini üretme, rol değişikliği ya da devre dışı bırakma aynı anda gelirse iptal edilmiş bağlantıyla parola değişmez.
   - IP başına dakikada 10 deneme sınırı vardır, aşımda "Çok fazla deneme". Bu sınır davetinkinden ayrı sayılır. Sınır denetlenemiyorsa istek reddedilir.
5. **Yetki ve kurum sınırı.** Bağlantı üretme ve bekleyen bağlantı bilgisi yalnız Sahip'e açıktır; diğer roller "yetki yok" alır. Başka kurumun kullanıcısı, var olmayan ya da biçimi bozuk kimlikle aynı "bulunamadı" yanıtını alır ve değişmez.
6. **Olay kaydı.** Bağlantı üretme, kullanma (parolanın yenilenmesi) ve Requirement 3'teki her iptal olay kaydına yazılır: zaman, kurum, işlemi yapan (komutta: işletmeci; kullanımda: kişinin kendisi) ve etkilenen kullanıcının kimliği.
   - Ad, e-posta, parola ve bağlantı yazılmaz. Süre dolması olay yazmaz; yenisinin eskisini geçersiz kılması üretme kaydıyla anlaşılır.
   - İşlem ve kaydı birlikte gerçekleşir; biri olmazsa diğeri de olmaz.

## User experience
- **Flow (Sahip):** Ayarlar → Kullanıcılar → bir ad → "Parola yenileme bağlantısı üret" → onay → "Bağlantı üret" → bağlantı görünür → "Bağlantıyı kopyala" → "Kullanıcıya dön".
- **Flow (kişi):** giriş ekranındaki yönlendirme → Sahip'ten bağlantı → "Parolanızı yenileyin" → "Parolayı kaydet" → "Parolanız yenilendi" → "Giriş yap".
- **States (kullanıcı ayrıntısı):** *ayrıntı*, *onay*, *onay — bekleyen var* ("Bekleyen bağlantı geçersiz olacak." eklenir), *üretiliyor* (düğme kapalı), *bağlantı hazır* (bağlantı, son geçerlilik zamanı, "Bu bağlantı bir daha gösterilmez."), *bekleyen bağlantı*, *hata*, *başkası değiştirdi*, *devre dışı kullanıcı* ve *kendi kaydı* (düğme yoktur). Diğer durumlar spec 0009'daki gibidir.
- **Mevcut onaylar:** rol değiştirme ve devre dışı bırakma onayına, kişinin bekleyen bağlantısı varsa "Bekleyen parola yenileme bağlantısı geçersiz olacak." eklenir. Sahip'in Sahip'likten çıkmasındaki cümle "Oluşturduğu bekleyen davetler ve parola yenileme bağlantıları iptal edilecek." olur.
- **States (parola yenileme ekranı):** *yükleniyor*, *form*, *alan hatası*, *kaydediliyor*, *başarılı*, *geçersiz bağlantı*, *çok fazla deneme*, *bağlantı hatası* ve *belirsiz sonuç*: önceki kaydın yanıtı alınamamışsa ve bağlantı artık geçersizse "Parolanız yenilenmiş olabilir" ve "Giriş yap" görünür.
- **States (giriş ekranı):** forma "Parolanızı mı unuttunuz? Kurumunuzun sahibinden bağlantı isteyin. Kurumun tek sahibi sizseniz ürünü size kuran kişiyle görüşün." yazısı eklenir; gerisi değişmez.
- **Design reference:** https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1798885728-80d9` (2027-01-02).
  Artboard'lar: "Parola yenileme bağlantısı üret", "Parolanızı yenileyin" ve "Giriş — parolasını unutan kişi" (spec 0011); durumlar Tweaks › state altındadır. Mockup'ta olmayan metinler için bu spec geçerlidir.
- **Accessibility:** spec 0008'deki kurallar geçerlidir: klavye, görünür etiket, hatanın alanına bağlanması, onayda odak, sonucun duyurulması, 44 px, 4.5:1, 390 px.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu; Kimlik doğrulama ve RBAC — `docs/domain.md`, Sensitive areas 1 ve 2. Plan onayı ve triage insandadır; bu alandaki kriter ship'te taşınamaz.
- Split: önerilmedi; iki yetenek (Sahip'in ve işletmecinin üretmesi) aynı bağlantıyı ve aynı yenileme ekranını paylaşır, ayrılırsa tek Sahip'li pilot kurum çözümsüz kalır. Tek spec: aslidurucan, 2027-01-02.
- Yeni oturumsuz yüzey: parola yenileme ekranı, davet ve public teklif bağlantısının yanında üçüncüdür. `docs/domain.md` ve `docs/security.md` bu işte güncellenir.
- Yetki matrisi değişmez; bağlantı üretmek `users.write` iznini ister (spec 0010).
- Kabul edilen risk: bağlantıyı üreten Sahip onu kendisi kullanıp o kişi olarak girebilir. Üretim ve kullanım olay kaydına düşer (aslidurucan, 2027-01-02).
- İşletmecinin e-postayı veren kişinin gerçekten Sahip olduğunu doğrulaması ürünün dışındadır.
- Kapsam dışı: bekleyen bağlantı için ayrı iptal düğmesi (yenisini üretmek eskisini geçersiz kılar), kullanıcı listesinde bekleyen bağlantı bilgisi, kişiye parolasının yenilendiğinin bildirilmesi, e-posta gönderimi, oturum açıkken parola değiştirme, ikinci doğrulama adımı.

## Acceptance criteria
- [x] AC-1 — Uçtan uca: Sahip bağlantı üretir; kişi bağlantıyla parolasını yeniler ve yeni parolasıyla, aynı rol ve kayıtlarla girer. Başka bir Sahip için de çalışır.
- [x] AC-2 — Üretme kuralları:
  - Sahip kendisi ve devre dışı kullanıcı için üretemez; istek elle gönderilse de reddedilir.
  - Üretimden sonra, yeni parola kaydedilene kadar eski parola ve açık oturumlar çalışır.
  - Eski bilgiyle yapılan üretim uygulanmaz; iki Sahip aynı anda üretirse tek geçerli bağlantı kalır.
- [x] AC-3 — İşletmeci komutu:
  - Tek etkin Sahip için geliştirme ortamı dışında da bağlantı üretir; bağlantı çalışır ve öncekini geçersiz kılar. Kabul edilmemiş ikinci Sahip daveti sonucu değiştirmez.
  - Bilinmeyen e-posta, Sahip olmayan kullanıcı, devre dışı Sahip ve başka etkin Sahip'i olan kurumda nedenini yazar, başarısız biter ve hiçbir şey değişmez.
- [x] AC-4 — Parola yenilenince:
  - İki ayrı tarayıcıdaki oturum bir sonraki istekte kapanmıştır ve tazelenemez; eski parola reddedilir.
  - Kilitlenmiş hesap, yeni parolayla hemen girer.
  - Aynı anda eski parolayla gelen giriş ya da tazeleme açık oturum bırakmaz.
  - Oturum deposuna ulaşılamazsa parola değişmez; depo dönünce aynı bağlantı çalışır.
- [x] AC-5 — Geçersiz bağlantı:
  - Süresi dolmuş, kullanılmış, yenilenmiş, iptal edilmiş ve hiç var olmamış bağlantıların yanıtı aynıdır.
  - Sahte saatle, 24 saatin bir an öncesi kabul edilir, tam 24. saatin sonu reddedilir.
  - Aynı IP'den bir dakikadaki 11. deneme "Çok fazla deneme" alır; davet ekranının sınırı bundan etkilenmez.
  - Aynı anda gelen iki kayıttan yalnız biri başarılı olur.
- [x] AC-6 — İptal:
  - Kişinin rolü değişince ya da kişi devre dışı kalınca bağlantısı geçersizdir; yeniden etkinleşince geri gelmez. Aynı anda gelen kayıt ve devre dışı bırakmadan sonra bağlantı geçerli değildir ve açık oturum yoktur.
  - Sahip'liği biten kişinin ürettiği bağlantılar geçersizdir, aynı anda ürettiği de; başka Sahip'in ve işletmecinin ürettikleri geçerli kalır.
- [x] AC-7 — Parola sınırları: 12 ve 128 karakter kabul edilir; 11 ve 129 karakter ile eşleşmeyen tekrar reddedilir ve bağlantı tükenmez.
- [x] AC-8 — Yetki ve kurum sınırı:
  - Satış, Finans ve Görüntüleyici 403 alır; oturumsuz üretme isteği 401 alır.
  - Başka kurumun kullanıcısı için istek, var olmayan ve bozuk kimlikle aynı 404'ü alır; o kullanıcının parolası, oturumu ve bekleyen bağlantısı değişmez.
- [x] AC-9 — Olay kaydı ve gizlilik: Requirement 6'daki her olay bir kez yazılır, kayıt yazılamazsa işlem de gerçekleşmez. Olay kaydında ad, e-posta, parola ve bağlantı; veritabanında ve uygulama loglarında düz metin parola ve bağlantı bulunmaz.
- [x] AC-10 — Ekranlar: User experience'taki her durum ve metin görünür; çift tıklama tek bağlantı üretir. İşlemler yalnız klavyeyle tamamlanır; odak, etiket, duyuru ve 390 px kuralları sağlanır.
- [x] AC-11 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir; önceki spec'lerin testleri zayıflatılmadan geçer.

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
| Review findings: real / noise / deferred | 4 / 0 / 0 (review 1–2; VERIFY: 2 noise) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
| Weighted token cost (`./scripts/tokens NNNN`) | 5.005.851 (ship anında; birleştirme sonrası ve hiçbir spec'e bağlanamayan kullanım hariç) |
