# Spec 0002 — Giriş ve oturum

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: done

## Intent
Kurumların sahip, satış, finans ve görüntüleyici rolündeki kullanıcıları e-posta ve parolayla giriş yapar.
Oturum, kullanıcının kurumunu ve rolünü sunucunun doğruladığı biçimde taşır.

Başarının ölçüsü:
- Oturumu olmayan hiç kimse Karne'ye ya da herhangi bir iç işleve ulaşamaz. Bu B-5'i kapatır.
- Giriş kaba kuvvete ve hesap tahminine karşı korunur.
- Oturum çalındığında iptal edilir.
- Giriş ve oturum olayları silinemeyen bir kayda yazılır.

Bilinçli olarak yapılmayanlar:
- Kiracı izolasyonunun veri katmanında zorlanması, RBAC hattı ve yetki reddi kaydı. Bunlar spec 0003'te.
- Kayıt ve davet, parola sıfırlama ve değiştirme.
- OIDC/SSO.
- Kullanıcı ve kurum yönetimi ekranları.

Kullanıcılar bu dilimde yalnız geliştirme ortamındaki hazır veriden gelir.

## Requirements
1. **Giriş.** Kullanıcı e-posta ve parolayla giriş yapar.
   - E-posta sistem genelinde tektir.
   - Büyük-küçük harf farkı ve baştaki ya da sondaki boşluk aynı e-postayı değiştirmez.
   - Her kullanıcı tek bir kuruma ve tek bir role bağlıdır: sahip, satış, finans ya da görüntüleyici.
   - Kurum seçme adımı yoktur.
2. **Hatalı girişte ayırt edilemezlik.** Yanlış parola, var olmayan e-posta ve boş alan aynı mesajı ve aynı yanıtı verir.
   Yanıttan bir e-postanın kayıtlı olup olmadığı anlaşılamaz.
3. **Hesap kilidi.** Bir e-posta için kayan 15 dakikalık pencerede, son başarılı girişten bu yana 5 hatalı deneme olursa o e-postayla giriş 15 dakika kapanır.
   - Pencerenin dışında kalan eski hatalı denemeler sayılmaz.
   - Kilit süresince doğru parola da kabul edilmez.
   - Aynı davranış kayıtlı olmayan bir e-posta için de görülür.
4. **IP sınırı.** Aynı IP adresinden dakikada 10'dan fazla giriş denemesi reddedilir.
   Reddedilen deneme hesap kilidinden ayrı bir mesajla bildirilir.
5. **Oturum.** Başarılı giriş bir oturum açar.
   - Erişim süresi 15 dakikadır. Süre dolduğunda oturum arka planda tazelenir ve kullanıcı fark etmeden devam eder.
   - Süresi dolduğu için reddedilen bir istek, tazelemeden sonra bir kez otomatik yeniden denenir.
   - Sayfa yenilense de oturum sürer.
   - 7 gün hiç kullanılmayan ya da açılışından 30 gün geçmiş oturum sona erer ve kullanıcı yeniden giriş yapar.
   - Aynı tarayıcının sekmeleri tek bir oturumdur.
   - Aynı kullanıcı farklı tarayıcı ve cihazlarda ayrı oturumlar açabilir.
6. **Çıkış.** "Çıkış" yalnız o oturumu kapatır.
   - Kapanan oturumla hiçbir işlem yapılamaz.
   - Aynı tarayıcının diğer sekmeleri ilk isteklerinde giriş ekranına döner.
   - Kullanıcının başka tarayıcı ve cihazlardaki oturumları sürer.
7. **Çalınma belirtisi.** Bir oturumun tazeleme kanıtı ikinci kez kullanılırsa o oturum tamamen iptal edilir.
   Kanıtı tutan herkes giriş ekranına döner.
8. **Varsayılan ret.** Oturum olmadan iç işlevlerin hiçbiri (Karne dahil) çalışmaz.
   - Açık kalanlar yalnız giriş ve sağlık kontrolüdür.
   - Oturumu olmayan kullanıcı uygulamayı açtığında giriş ekranını görür.
   - Girişten sonra her zaman Karne açılır.
   - Oturum açıkken giriş ekranı açılırsa Karne'ye yönlenir.
9. **Kurum ve rol oturumdan gelir.** Kurum ve rol bilgisi istemcinin söylediğinden değil, sunucunun doğruladığı oturumdan gelir.
   - Değiştirilmiş ya da imzası geçersiz bir oturum kanıtı reddedilir.
   - Karne ve üst çubuk, oturumun kurumunu gösterir.
   - Bu dilimde oturumu olan her rol Karne'yi okuyabilir. Rol matrisinin zorlanması spec 0003'tedir.
10. **Giriş ve oturum olay kaydı.** Şu olaylar zaman, kurum (biliniyorsa), kullanıcı (biliniyorsa) ve IP ile kaydedilir:
    - başarılı giriş, başarısız giriş, kilitlenme, IP sınırı aşımı;
    - çıkış, tazeleme kanıtının tekrar kullanılması.

    Kayıt yalnız eklenir; güncellenemez ve silinemez (BR-21).
11. **Gizli bilgiler.** Parolalar ve tazeleme kanıtları ne veritabanında ne loglarda düz metin olarak bulunur.
    Parola yalnız güçlü, tek yönlü bir özetle saklanır.
12. **Hazır veri.** Geliştirme ortamında iki kurum yüklenir: "Boreas Mühendislik" ve "Kuzey Enerji".
    - Her kurumda her rolden birer kullanıcı olur.
    - Parolalar ortam yapılandırmasından gelir; depoda parola yoktur.
    - Parola tanımlanmamışsa ya da 12 karakterden kısaysa hazır veri yüklenmez ve bu açıkça bildirilir.
    - Varsayılan parola yoktur.
    - Production ortamında hazır veri hiç yüklenmez.

## User experience
- **Flow:**
  - Oturumu yoksa: kullanıcı giriş ekranında e-posta ve parolasını girer, "Giriş yap"a basar ve Karne açılır.
  - Oturumu varsa: Karne doğrudan açılır.
  - Karne açıkken üst çubukta "Ad Soyad · Rol · Kurum" ve "Çıkış" görünür.
  - "Çıkış" kullanıcıyı giriş ekranına döndürür.
- **States (giriş ekranı):**
  - *varsayılan:* "Giriş yap" başlığı ve "Kurumunuzun hesabıyla devam edin." alt başlığı. E-posta ve Parola alanları, "Giriş yap" düğmesi.
    Altında "Hesabınız yok mu? Kurumunuzun yöneticisi sizi davet eder." notu (bağlantı değildir).
  - *gönderiliyor:* düğme "Giriş yapılıyor…" der ve devre dışıdır; ikinci gönderim olmaz.
  - *hatalı:* "E-posta veya parola hatalı." mesajı görünür ve alanlar hata olarak işaretlenir. E-posta korunur, parola temizlenir.
  - *kilitli:* "Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin."
  - *IP sınırı:* "Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin."
  - *sunucuya ulaşılamıyor:* "Giriş şu anda yapılamıyor. Lütfen biraz sonra tekrar deneyin." Form korunur ve tekrar gönderilebilir.
- **States (Karne ve kabuk, 0001'e ek):**
  - *oturum açık:* üst çubukta kullanıcı adı, rol, kurum ve "Çıkış" görünür. Telefonda bunlar menü çubuğuna sığar.
  - *oturum sona erdi:* kullanıcı giriş ekranına döner.
  - *yetki yok:* bu dilimde yok. Karne oturumu olan bütün rollere açıktır; rol matrisi spec 0003'te gelir.
- **Design reference:** Claude artifact "Şirket Karnesi — Giriş ve boş Karne mockup (spec 0001/0002)",
  https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1797758541-3105` (2026-12-20).
  Bu spec için artboard'lar:
  - "Giriş" (Tweaks › state: varsayılan / hatalı / kilitli / gönderiliyor).
    IP sınırı ve sunucuya ulaşılamıyor durumları "kilitli" durumunun yerleşimini kullanır.
  - "Karne — boş durum (masaüstü)" ve "Karne — boş durum (telefon)": üst çubuktaki kullanıcı, rol, kurum ve "Çıkış".
- **Accessibility:**
  - Alanların görünür etiketleri vardır.
  - Hata, kilit ve sınır mesajları `role="alert"` ile duyurulur. Mesajdan sonra odak e-posta alanına döner.
  - Enter formu gönderir. Tab sırası: e-posta → parola → "Giriş yap".
  - Kontrast en az 4.5:1, dokunma hedefleri en az 44 px.
  - 390 px genişlikte yatay kaydırma olmaz.

## Constraints & out of scope
- Sensitive area: Kimlik doğrulama ve RBAC; Kiracı izolasyonu (tenant çözümleme) — `docs/domain.md`, Sensitive areas 1 ve 2.
  - Plan onayı ve triage insandadır.
  - Bu alandaki hiçbir kriter ship'te başka bir spec'e taşınamaz.
- Split: önerildi, 0002 "Giriş ve oturum" → 0003 "Kiracı izolasyonu ve RBAC hattı" (numara rezerve, `spec/0003`).
  - Kabul eden: aslidurucan, 2026-12-20.
  - Gerekçe: hassas alanda daha küçük review'lar.
  - 0003 şunları getirir: kurum filtresinin veri katmanında zorlanması, başka kurum kaydına 404, RBAC matrisinin izin listesi olarak zorlanması, yetki reddi kaydı ve ilgili mimari kurallar.
  - 0002 yine 15 kritere sahip. Bunlar tek bir kullanıcı yeteneğinin (giriş ve oturum) güvenlik yönleridir; ayrıca bölünmüyor.
- Kapsam dışı:
  - Kayıt, davet, parola sıfırlama ve değiştirme.
  - OIDC (Google, Microsoft) ve SSO.
  - Kullanıcı ve kurum yönetimi ekranları.
  - "Beni hatırla".
  - Kurum değiştirme ve çoklu kurum üyeliği.
  - RBAC matrisinin zorlanması ve yetki reddi kaydı (0003).
  - EventLog'un iş olayları ve okuma ekranı.
  - KVKK saklama süresi (B-4).
- Eşikler yapılandırmadadır: 5 deneme / 15 dakika, IP başına 10 deneme / dakika, 15 dakika / 7 gün / 30 gün.
  Değerler B-3'ün başlangıç değerleridir ve pilotla kalibre edilir.
- Karşılaştırmalarda Türkçe-I tuzağına düşülmez (`docs/conventions.md`): e-posta kültürden bağımsız normalleştirilir.
- Saat yalnız sunucu saatinden okunur. Süreler sahte saatle test edilir.
- Yük testi bu dilimde giriş ve tazeleme için bir duman senaryosu koşar.
  Duman senaryosu kimlik doğrulamalı Karne isteğine geçer. 429 davranışı entegrasyon testindedir.

## Acceptance criteria
- [ ] AC-1 — Hazır bir kullanıcı doğru e-posta ve parolayla giriş yapar ve Karne'yi görür.
  - Üst çubukta "Ad Soyad · Rol · Kurum" ve "Çıkış" vardır.
  - E-posta büyük harfle ya da baştaki/sondaki boşlukla yazılsa da giriş olur.
  - "İ/ı" içeren bir e-posta tr-TR kültüründe doğru eşleşir.
- [ ] AC-2 — Yanlış parola, kayıtlı olmayan e-posta ve boş alan aynı "E-posta veya parola hatalı." mesajını ve aynı yanıtı verir.
  - Oturum açılmaz.
  - E-posta korunur, parola temizlenir.
- [ ] AC-3 — Hesap kilidi:
  - Bir e-posta için 15 dakikalık pencerede 5. hatalı denemeden sonra 15 dakika boyunca o e-postayla giriş reddedilir ve kilit mesajı görünür.
  - Kilit süresince doğru parola da reddedilir; süre dolunca kabul edilir.
  - Pencerenin dışına düşen hatalı denemeler sayılmaz.
  - Başarılı bir giriş sayacı sıfırlar.
  - Kayıtlı olmayan bir e-posta da 5. denemeden sonra aynı kilit yanıtını alır.
  - Her sınır, sahte saatle sınırın bir an öncesi ve sonrası için doğrulanır.
- [ ] AC-4 — IP sınırı:
  - Aynı IP'den bir dakika içinde 11. giriş denemesi 429 ile reddedilir.
  - Ekranda "Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin." görünür.
  - Dakika dolunca deneme yeniden kabul edilir.
- [ ] AC-5 — Gönderim ve sunucu hatası:
  - Gönderim sürerken düğme "Giriş yapılıyor…" der ve devre dışıdır.
  - Çift tıklama tek deneme sayılır.
  - Sunucuya ulaşılamazsa "Giriş şu anda yapılamıyor…" görünür ve form tekrar gönderilebilir.
- [ ] AC-6 — Varsayılan ret (B-5'i kapatır):
  - Oturumu olmayan bir istek, Karne dahil hiçbir iç işlevden veri alamaz ve 401 alır.
  - Sağlık kontrolü açık kalır.
  - Oturumsuz açılan uygulama giriş ekranını gösterir.
  - Girişten sonra Karne açılır.
  - Oturum açıkken giriş ekranı açılırsa Karne'ye yönlenir.
- [ ] AC-7 — Oturum süreleri:
  - 15 dakikalık erişim süresi dolduğunda kullanıcı fark etmeden devam eder.
  - Süre dolduğu için reddedilen istek, tazelemeden sonra bir kez yeniden denenir ve başarılı olur.
  - Sayfa yenilense de oturum sürer.
  - 7 gün kullanılmayan oturum ve açılışından 30 gün geçen oturum sona erer; kullanıcı giriş ekranına döner.
  - Her sınır, sahte saatle sınırın bir an öncesi ve sonrası için doğrulanır.
- [ ] AC-8 — "Çıkış":
  - Sonrasında o oturumla hiçbir işlem yapılamaz ve kullanıcı giriş ekranındadır.
  - Aynı tarayıcının diğer sekmesi ilk isteğinde giriş ekranına döner.
  - Aynı kullanıcının başka bir tarayıcıdaki oturumu çalışmayı sürdürür.
- [ ] AC-9 — Bir tazeleme kanıtı ikinci kez kullanıldığında o oturum tamamen iptal edilir.
  - Hem eski hem yeni kanıt reddedilir.
  - Olay kaydedilir.
- [ ] AC-10 — Kurum ve rol, sunucunun doğruladığı oturumdan gelir:
  - Kurum ya da rol bilgisi değiştirilmiş veya imzası geçersiz bir oturum kanıtı 401 alır.
  - Karne yanıtı ve üst çubuk, oturumun kurumunu ve rolünü gösterir.
  - "Kuzey Enerji" kullanıcısı "Boreas Mühendislik" adını hiçbir yanıtta görmez.
- [ ] AC-11 — Şu olayların her biri zaman, kurum (biliniyorsa), kullanıcı (biliniyorsa) ve IP ile kaydedilir:
  - başarılı giriş, başarısız giriş, kilitlenme, IP sınırı aşımı;
  - çıkış, tazeleme kanıtının tekrar kullanılması.

  Bir kaydı güncelleme ya da silme girişimi başarısız olur.
- [ ] AC-12 — Parola ve tazeleme kanıtı veritabanında ve uygulama loglarında düz metin olarak bulunmaz.
  Bir test, girişten sonra veritabanını ve log çıktısını tarayarak bunu doğrular.
- [ ] AC-13 — Hazır veri:
  - Development ortamında iki kurum ve 8 kullanıcı yüklenir.
  - Parola yapılandırılmamışsa ya da 12 karakterden kısaysa hazır veri yüklenmez ve açık bir mesaj yazılır.
  - Production ortamında hazır veri hiç yüklenmez.
- [ ] AC-14 — Giriş ekranı erişilebilirliği:
  - Etiketler görünürdür.
  - Hata, kilit ve sınır mesajları `role="alert"` ile duyurulur ve odak e-posta alanına döner.
  - Tab sırası: e-posta → parola → "Giriş yap". Enter formu gönderir.
  - 390 px genişlikte yatay kaydırma olmaz.
- [ ] AC-15 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir.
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
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
