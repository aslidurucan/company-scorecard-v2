# Spec 0009 — Rol ve erişim yönetimi

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0009-plan.md`
- Self-critique: done

## Intent
Kurumun sahibi, görevi değişen kişinin rolünü değiştirmek ve ayrılan kişinin erişimini kapatmak ister. Bugün bunun yolu yok.
Bu iş, spec 0008 ile gelen kullanıcıların yönetimini Sahip'in eline verir.

Başarının ölçüsü:
- Rolü değişen ya da devre dışı kalan kişinin eski erişimi hemen biter; geride bıraktığı davetle geri dönemez.
- Hiçbir kurum sahipsiz kalmaz ve kimse başka kurumun kullanıcısını değiştiremez.

Bilinçli olarak yapılmayanlar: kullanıcı silme, tekliflerin toplu devri, parola yenileme.

## Requirements
1. **Rol değiştirme.** Sahip, kurumundaki başka bir etkin kullanıcının rolünü değiştirir.
   - Değişiklikle birlikte o kullanıcının bütün oturumları kapanır; eski rolün yetkisiyle yapılan bir sonraki istek reddedilir. Kullanıcı yeniden girince yeni rolle devam eder.
   - Değişiklikle aynı anda gelen giriş ya da oturum tazeleme, eski rolle açık bir oturum bırakmaz.
   - Aynı rolü seçmek bir şey değiştirmez, oturum kapatmaz.
   - Kişinin teklif ve işleri, yeni rolü teklif yazamasa da onda kalır.
   - Oturumların kapatıldığı doğrulanamazsa işlem başarısızdır ve Sahip'e söylenir; "kaydedildi" denmez. Rol ve durum eski halinde kalır. Kişinin oturumu yine de kapanmış olabilir; işlemi yeniden denemek onu tamamlar.
2. **Devre dışı bırakma ve etkinleştirme.** Sahip, başka bir kullanıcıyı devre dışı bırakabilir ve sonra yeniden etkinleştirebilir.
   - Devre dışı kalanın bütün oturumları hemen kapanır; yeni giriş ve oturum tazeleme reddedilir. Başarısızlıkta ve eş zamanlı girişte Requirement 1'deki kurallar geçerlidir.
   - Giriş denemesi, parola doğru olsa da hatalı parola gibi işlenir: yanıt aynıdır, deneme hesap kilidine sayılır ve fark yanıt süresinden de anlaşılmaz. Hesabın devre dışı olduğu söylenmez; gerçek neden yalnız olay kaydındadır.
   - Devre dışı kullanıcının rolü değiştirilemez; önce etkinleştirilir.
   - Yeniden etkinleşen kişi eski parolası ve rolüyle girer; eski oturumları geri gelmez. Kullanıcı silinmez; e-postası yeniden davet edilemez.
   - Teklif ve işleri onda kalır. Adı, göründüğü her yerde (teklif ve iş listeleri, ayrıntıları, sorumlu filtresi) "(devre dışı)" ekini alır. Yeni teklife sorumlu seçilemez.
   - Sahip onun tekliflerini yönetmeye devam eder. Taslağı, sorumlusu değişmeden de düzenlenebilir; aynı kural rolü artık teklif yazamayan kişinin taslağı için de geçerlidir.
3. **Son sahip korunur.** İlk sahibi daveti kabul etmiş her kurumda her an en az bir etkin Sahip bulunur.
   - Sahip kendi rolünü değiştiremez ve kendini devre dışı bırakamaz; bunu yalnız başka bir Sahip yapar.
   - İşlemi yapanın etkin Sahip olduğu, değişiklik anında yeniden denetlenir. İki sahip aynı anda birbirinin rolünü değiştirse ya da birbirini devre dışı bıraksa biri başarılı olur; diğerinin işlemi uygulanmaz, oturumu kapanmıştır ve giriş ekranına döner.
   - Daveti kabul edilmemiş Sahip, etkin sayılmaz.
4. **Ayrılan Sahip'in davetleri.** Bir Sahip başka role geçince ya da devre dışı kalınca, bağlantısını en son onun ürettiği (oluşturduğu ya da yenilediği) bekleyen davetler aynı işlemde iptal olur.
   - Aynı anda oluşturduğu ya da yenilediği davet de geçerli kalmaz.
   - Başka bir Sahip'in ürettiği bağlantılar ve işletmecinin açtığı ilk davet etkilenmez. Yeniden etkinleştirme, iptal edilen daveti geri getirmez.
5. **Eş zamanlı değişiklik.** Sahip, ekranda gördüğünden sonra değişmiş bir kullanıcıyı değiştirmeye çalışırsa işlem yapılmaz; güncel durum gösterilir ve yeniden denemesi istenir.
6. **Yetki ve kurum sınırı.** Bu işlevler yalnız Sahip'e açıktır; diğer roller "yetki yok" alır. Başka kurumun kullanıcısı, var olmayan ya da biçimi bozuk kimlikle aynı "bulunamadı" yanıtını alır ve değişmez.
7. **Olay kaydı.** Rol değişikliği (eski ve yeni rol), devre dışı bırakma, etkinleştirme ve Requirement 4'teki her davet iptali olay kaydına yazılır: zaman, kurum, işlemi yapan ve etkilenen kullanıcının ya da davetin kimliği. Ad ve e-posta yazılmaz. İşlem ve kaydı birlikte gerçekleşir.

## User experience
- **Flow:** Ayarlar → Kullanıcılar → bir ad → yeni rolü seçip "Rolü değiştir" ya da "Devre dışı bırak" → onay → sonuç aynı sayfada görünür. Devre dışı kullanıcıda yalnız "Yeniden etkinleştir" vardır ve onay istemez.
- **Rol seçimi:** kullanıcının bugünkü rolüyle başlar. Aynı rol seçiliyken "Rolü değiştir" onay açmaz, "Kullanıcı zaten bu rolde." yazar.
- **Onay metinleri:** mockup'taki gibidir. Kişi Sahip'se ve Sahip olmaktan çıkacaksa ya da devre dışı kalacaksa "Oluşturduğu bekleyen davetler iptal edilecek." cümlesi eklenir.
- **Başarı metinleri** (ad ve rol örnektir):
  - Rol: "Rol Finans olarak değişti. Derya Akın yeniden giriş yapacak."
  - Devre dışı bırakma: "Derya Akın devre dışı bırakıldı ve oturumu kapandı."
  - Etkinleştirme: "Derya Akın yeniden etkinleştirildi. Eski parolasıyla girebilir."
- **States (liste):** "Durum" sütununa Devre dışı eklenir.
- **States (kullanıcı ayrıntısı):** *ayrıntı*, *rol onayı*, *devre dışı onayı*, *kaydediliyor*, *başarılı*, *hata*, *başkası değiştirdi*, *devre dışı kullanıcı*, *kendi kaydı* (düğme yoktur, nedeni yazılıdır). Yükleniyor, bulunamadı ve "yetki yok" spec 0003'teki gibidir.
- **Design reference:** https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1798374736-a866` (2026-12-27).
  Artboard: "Kullanıcı yönetimi — rol ve devre dışı bırakma (spec 0009)"; durumlar Tweaks › state altındadır. Yukarıdaki metinlerden mockup'ta olmayanlar için bu spec geçerlidir.
- **Accessibility:** spec 0008'deki kurallar geçerlidir: klavye, etiket, onayda odak, sonucun duyurulması, 44 px, 4.5:1, 390 px.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu; Kimlik doğrulama ve RBAC — `docs/domain.md`, Sensitive areas 1 ve 2. Plan onayı ve triage insandadır; bu alandaki kriter ship'te taşınamaz.
- Spec 0008'den ayrıldı ve onun ship olmasını bekledi (ship: 2027-01-02). Kabul eden: aslidurucan, 2026-12-27.
- Split: rol ve erişim için iki spec değerlendirildi; tek spec kaldı, çünkü ikisi aynı oturum kapatma ve son sahip kurallarını paylaşır — aslidurucan, 2027-01-02.
- Yetki matrisi değişmez; yazma izni `users.write` spec 0010 ile geldi.
- Rol değişikliğinin 15 dakikaya kadar gecikmesi (spec 0003, Requirement 8) bu işlevde geçerli değildir; oturumlar kapatılır. `docs/security.md` bu işte güncellenir.
- Kapsam dışı: kullanıcı silme ve KVKK silme talebi (B-4), teklif ve işlerin toplu devri, parola yenileme (B-22), kullanıcının kendi bilgilerini değiştirmesi.

## Acceptance criteria
- [x] AC-1 — Rol değiştirme:
  - Kullanıcının iki ayrı tarayıcıdaki oturumu da bir sonraki istekte kapanmıştır, tazelenemez; yeniden girince yeni rolün yetkileri geçerlidir.
  - Aynı anda gelen giriş ya da tazeleme, eski rolle açık oturum bırakmaz.
  - Aynı rol seçilince oturum açık kalır ve olay yazılmaz.
  - Oturum deposuna ulaşılamazsa "kaydedildi" denmez, rol ve durum değişmez; depo dönünce yeniden deneme işlemi tamamlar.
- [x] AC-2 — Devre dışı bırakma:
  - Açık oturumlar bir sonraki istekte kapanmıştır; tazeleme reddedilir. Aynı anda gelen giriş ya da tazeleme açık oturum bırakmaz.
  - Doğru parolayla giriş, hatalı parolayla aynı yanıtı alır, aynı adımlardan geçer ve aynı sayıda denemede hesap kilitlenir; neden olay kaydında görünür.
  - Devre dışı kullanıcının rolü, istek elle gönderilse de değişmez. E-postası yeniden davet edilemez.
  - Yeniden etkinleşen kişi eski parolası ve rolüyle girer; eski oturumu çalışmaz.
- [x] AC-3 — Kişinin kayıtları:
  - Devre dışı kişinin adı teklif ve iş listelerinde, ayrıntılarında ve sorumlu filtresinde "(devre dışı)" ekiyle görünür; yeni teklifte sorumlu olarak listelenmez ve elle gönderilse de reddedilir.
  - Sahip onun teklifini gönderebilir ve taslağını sorumlusunu değiştirmeden düzenleyebilir; rolü Finans ya da Görüntüleyici olan kişinin taslağında da böyledir.
- [x] AC-4 — Son sahip:
  - Sahip kendi rolünü değiştiremez, kendini devre dışı bırakamaz; istek elle gönderilse de reddedilir.
  - İki sahip aynı anda birbirini düşürdüğünde kurumda tam bir etkin Sahip kalır; kaybedenin işlemi uygulanmaz ve bir sonraki isteği giriş ister.
- [x] AC-5 — Ayrılan Sahip'in davetleri:
  - Rolü düşen ya da devre dışı kalan Sahip'in oluşturduğu ve yenilediği davetler listeden çıkar, bağlantıları geçersizdir; aynı anda oluşturduğu davet de geçerli kalmaz.
  - Başka Sahip'in oluşturduğu ya da sonradan yenilediği davet geçerli kalır. Yeniden etkinleştirme iptal edilen daveti geri getirmez.
- [x] AC-6 — Eş zamanlı değişiklik: eski bilgiyle yapılan değişiklik uygulanmaz; ekran güncel durumu ve yeniden deneme isteğini gösterir.
- [x] AC-7 — Yetki ve kurum sınırı:
  - Satış, Finans ve Görüntüleyici her işlevde 403 alır; oturumsuz istek 401 alır.
  - Başka kurumun kullanıcısı üzerinde her işlev, var olmayan ve bozuk kimlikle aynı 404'ü alır; kullanıcı ve davetleri değişmez.
- [x] AC-8 — Olay kaydı: Requirement 7'deki her olay bir kez yazılır; ad ve e-posta içermez. Kayıt yazılamazsa işlem de gerçekleşmez.
- [x] AC-9 — Ekran durumları ve erişilebilirlik: User experience'taki her durum ve metin görünür; aynı rol seçilince onay açılmaz; işlemler yalnız klavyeyle tamamlanır; 390 px genişlikte sayfa yatay kaymaz.
- [x] AC-10 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir; önceki spec'lerin testleri zayıflatılmadan geçer.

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
| Review findings: real / noise / deferred | 7 / 1 / 0 (review 1–2; VERIFY: 1 noise; davet ekranındaki eş kusur B-29) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
| Weighted token cost (`./scripts/tokens NNNN`) | 4.518.665 (ship anında; birleştirme sonrası ve hiçbir spec'e bağlanamayan kullanım hariç) |
