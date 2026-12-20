# Spec 0002 — Tenant'lı giriş ve RBAC

- Status: Draft
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: pending

## Intent
Kurumların sahip, satış, finans ve görüntüleyici rolündeki kullanıcıları e-posta ve parolayla giriş yapar.
Her kullanıcı yalnız kendi kurumunun verisini görür. Başarının ölçüsü:
- Oturumu olmayan hiç kimse Karne'ye ya da herhangi bir iç işleve ulaşamaz. Bu, B-5'i kapatır.
- Bir kurumun kullanıcısı başka bir kurumun kaydını istediğinde "yok" yanıtı alır.
- Her istek rol matrisine göre yetkilendirilir. Matriste olmayan bir işlem reddedilir.
- Güvenlik olayları silinemeyen bir kayda yazılır.

Bilinçli olarak yapılmayanlar: kayıt ve davet akışı, parola sıfırlama ve değiştirme, OIDC/SSO,
kullanıcı ve kurum yönetimi ekranları. Kullanıcılar bu dilimde yalnız geliştirme ortamındaki hazır
veriden gelir.

## Requirements
1. **Giriş.** Kullanıcı e-posta ve parolayla giriş yapar.
   - E-posta sistem genelinde tektir; büyük-küçük harf ve baştaki/sondaki boşluk farkı aynı e-posta sayılır.
   - Her kullanıcı tek bir kuruma ve tek bir role (sahip, satış, finans, görüntüleyici) bağlıdır. Kurum seçme adımı yoktur.
2. **Hatalı girişte ayırt edilemezlik.** Yanlış parola, var olmayan e-posta ve boş alan aynı mesajı verir.
   Yanıttan bir e-postanın kayıtlı olup olmadığı anlaşılamaz.
3. **Hesap kilidi.** Bir e-posta için art arda 5 hatalı denemeden sonra o e-postayla giriş 15 dakika kapanır.
   - Kilit süresince doğru parola da kabul edilmez.
   - Aynı davranış kayıtlı olmayan bir e-posta için de görülür.
   - Başarılı bir giriş hatalı deneme sayacını sıfırlar.
4. **IP sınırı.** Aynı IP adresinden dakikada 10'dan fazla giriş denemesi reddedilir. Reddedilen deneme ayrıca bildirilir.
5. **Oturum.** Başarılı giriş bir oturum açar.
   - Kullanıcı 15 dakikalık erişim süresi dolduğunda fark etmeden devam eder; oturum arka planda tazelenir.
   - Sayfa yenilense de oturum sürer.
   - 7 gün hiç kullanılmayan ya da açılışından 30 gün geçen oturum sona erer. Kullanıcı yeniden giriş yapar.
   - Aynı kullanıcı birden çok cihazda oturum açabilir.
6. **Çıkış.** "Çıkış" yalnız o oturumu kapatır. Kapanan oturumla hiçbir işlem yapılamaz; aynı kullanıcının diğer oturumları sürer.
7. **Çalınma belirtisi.** Bir oturumun tazeleme kanıtı ikinci kez kullanılırsa o oturum tamamen iptal edilir.
   Kanıtı tutan herkes giriş ekranına döner.
8. **Varsayılan ret.** Oturum olmadan iç işlevlerin hiçbiri (Karne dahil) çalışmaz.
   - Açık kalanlar yalnız giriş ve sağlık kontrolüdür.
   - Oturumu olmayan kullanıcı uygulamayı açtığında giriş ekranını görür. Giriş yapınca Karne'ye geçer.
9. **Kiracı izolasyonu.** Her veri okuması ve yazması, oturumun kurumuyla sınırlıdır.
   - Kurum bağlamı olmadan veri erişimi çalışmaz.
   - Başka kurumun kaydı kimliğiyle istendiğinde yanıt, var olmayan kaydın yanıtıyla aynıdır: "bulunamadı".
   - Kurum ve rol bilgisi istemcinin söylediğinden değil, sunucunun doğruladığı oturumdan gelir.
10. **RBAC.** Her işlem, `docs/security.md` RBAC matrisine göre yetkilendirilir.
    - Matris bir izin listesidir: matriste yer almayan işlem bütün rollere kapalıdır.
    - Bu dilimde matrisin tek etkin hücresi "Karne okuma"dır; dört rolün hepsine açıktır.
    - Diğer hücreler, ilgili modülü getiren spec'lerle etkinleşir.
11. **Güvenlik olay kaydı.** Şu olaylar zaman, kurum (biliniyorsa), kullanıcı (biliniyorsa) ve IP ile kaydedilir:
    - başarılı giriş, başarısız giriş, kilitlenme, IP sınırı aşımı,
    - çıkış, tazeleme kanıtının tekrar kullanılması, yetki reddi.

    Kayıt yalnız eklenir; güncellenemez ve silinemez (BR-21).
12. **Gizli bilgiler.** Parolalar ve tazeleme kanıtları ne veritabanında ne loglarda düz metin olarak bulunur.
    Parola yalnız güçlü, tek yönlü bir özetle saklanır.
13. **Hazır veri.** Geliştirme ortamında iki kurum yüklenir: "Boreas Mühendislik" ve "Kuzey Enerji".
    - Her kurumda her rolden birer kullanıcı olur.
    - Parolalar ortam yapılandırmasından gelir; depoda parola yoktur.
    - Parola tanımlanmamışsa hazır veri yüklenmez ve bu açıkça bildirilir. Varsayılan parola yoktur.
    - Production ortamında hazır veri hiç yüklenmez.

## User experience
- **Flow:** kullanıcı uygulamayı açar.
  - Oturumu yoksa: giriş ekranı → e-posta ve parola girer → "Giriş yap" → Karne.
  - Oturumu varsa doğrudan Karne açılır.
  - Üst çubukta "Ad Soyad · Rol · Kurum" ve "Çıkış" görünür. "Çıkış" giriş ekranına döndürür.
- **States (giriş ekranı):**
  - *varsayılan:* "Giriş yap" başlığı, "Kurumunuzun hesabıyla devam edin.", E-posta ve Parola alanları,
    "Giriş yap" düğmesi, "Hesabınız yok mu? Kurumunuzun yöneticisi sizi davet eder." notu (bağlantı değildir).
  - *gönderiliyor:* düğme "Giriş yapılıyor…" der ve devre dışıdır; ikinci gönderim olmaz.
  - *hatalı:* "E-posta veya parola hatalı." mesajı görünür. Alanlar hata olarak işaretlenir.
    E-posta korunur, parola temizlenir.
  - *kilitli:* "Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin." mesajı görünür.
  - *IP sınırı:* [NEEDS CLARIFICATION: IP sınırı aşıldığında ekranda hangi metin görünür? Mockup yalnız hesap kilidi metnini veriyor ve "15 dakika" IP sınırı için doğru değil.]
  - *sunucuya ulaşılamıyor:* "Giriş şu anda yapılamıyor. Lütfen biraz sonra tekrar deneyin."
    Form korunur, tekrar gönderilebilir.
- **States (Karne ve kabuk, 0001'e ek):**
  - *oturum açık:* üst çubukta kullanıcı adı, rol ve kurum, ayrıca "Çıkış". Telefonda bunlar menü çubuğuna sığar.
  - *oturum sona erdi:* kullanıcı giriş ekranına döner.
  - *yetki yok:* bu dilimde Karne bütün rollere açık olduğu için kullanıcıya görünen bir yetki yok durumu yoktur.
    Reddedilen işlem yalnız sunucuda ve olay kaydında görünür.
- **Design reference:** Claude artifact "Şirket Karnesi — Giriş ve boş Karne mockup (spec 0001/0002)",
  https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1797758541-3105` (2026-12-20).
  Bu spec için artboard'lar:
  - "Giriş" (Tweaks › state: varsayılan / hatalı / kilitli / gönderiliyor)
  - "Karne — boş durum (masaüstü)" ve "Karne — boş durum (telefon)": üst çubuktaki kullanıcı, rol, kurum ve "Çıkış".
- **Accessibility:**
  - Alanların görünür etiketleri vardır.
  - Hata ve kilit mesajları `role="alert"` ile duyurulur; hatadan sonra odak e-posta alanına döner.
  - Klavyeyle Enter formu gönderir. Tab sırası şöyledir: e-posta → parola → "Giriş yap".
  - Kontrast en az 4.5:1, dokunma hedefleri en az 44 px. Ekran 390 px genişlikte yatay kaydırmasız çalışır.

## Constraints & out of scope
- Sensitive area: Kimlik doğrulama ve RBAC; Kiracı izolasyonu (`docs/domain.md`, Sensitive areas 1 ve 2).
  Plan onayı ve triage insandadır. Bu alandaki hiçbir kriter ship'te başka spec'e taşınamaz.
- Split: [NEEDS CLARIFICATION: Spec yaklaşık 16 kriterle boyut sınırını aşıyor. İkiye bölünsün mü (0002 "Giriş ve oturum", 0003 "Kiracı izolasyonu, RBAC hattı ve güvenlik olay kaydı") yoksa tek spec olarak mı kalsın?]
- Kapsam dışı:
  - kayıt, davet, parola sıfırlama ve değiştirme;
  - OIDC (Google, Microsoft) ve SSO;
  - kullanıcı ve kurum yönetimi ekranları;
  - "beni hatırla";
  - kurum değiştirme ve bir kullanıcının birden çok kuruma bağlanması;
  - RBAC matrisinin Karne dışındaki hücreleri;
  - EventLog'un iş olayları (teklif, tahsilat vb.) ve okuma ekranı;
  - KVKK saklama süresi (B-4).
- Eşikler (5 deneme / 15 dakika, IP başına 10 deneme/dakika, 15 dk / 7 gün / 30 gün) yapılandırmadadır.
  Değerler B-3'ün başlangıç değerleridir ve pilotla kalibre edilir.
- Karşılaştırmalarda Türkçe-I tuzağına düşülmez (`docs/conventions.md`): e-posta kültürden bağımsız
  normalleştirilir.
- Saat yalnız sunucu saatinden okunur. Süreler sahte saatle test edilir.
- Yük testi bu dilimde giriş ve tazeleme için bir duman senaryosu koşar. 429 davranışı entegrasyon testindedir.
- [NEEDS CLARIFICATION: Hazır kullanıcı parolası en az kaç karakter olmalı; daha zayıf bir parola tanımlanırsa hazır veri yüklenmeyi reddetsin mi?]

## Acceptance criteria
- [ ] AC-1 — Hazır bir kullanıcı doğru e-posta ve parolayla giriş yapar ve Karne'yi görür.
  - Üst çubukta "Ad Soyad · Rol · Kurum" ve "Çıkış" vardır.
  - E-posta büyük harfle ya da baş/son boşlukla yazılsa da giriş olur.
  - "İ/ı" içeren bir e-posta tr-TR kültüründe doğru eşleşir.
- [ ] AC-2 — Yanlış parola, kayıtlı olmayan e-posta ve boş alan aynı "E-posta veya parola hatalı." mesajını ve aynı yanıtı verir.
  - Oturum açılmaz. E-posta korunur, parola temizlenir.
- [ ] AC-3 — Bir e-posta için art arda 5. hatalı denemeden sonra 15 dakika boyunca o e-postayla giriş reddedilir ve kilit mesajı görünür.
  - Kilit süresince doğru parola da reddedilir.
  - 15 dakika dolunca doğru parola kabul edilir.
  - Kilitten önceki bir başarılı giriş sayacı sıfırlar.
  - Kayıtlı olmayan bir e-posta da 5. denemeden sonra aynı kilit yanıtını alır.
- [ ] AC-4 — Aynı IP'den bir dakika içinde 11. giriş denemesi 429 ile reddedilir ve ekranda IP sınırı mesajı görünür. Dakika dolunca deneme yeniden kabul edilir.
- [ ] AC-5 — Gönderim sürerken düğme "Giriş yapılıyor…" der ve devre dışıdır. Çift tıklama tek deneme sayılır.
  - Sunucuya ulaşılamazsa "Giriş şu anda yapılamıyor…" mesajı görünür ve form tekrar gönderilebilir.
- [ ] AC-6 — Oturumu olmayan bir istek, Karne dahil hiçbir iç işlevden veri alamaz ve 401 alır. B-5'i kapatır.
  - Sağlık kontrolü açık kalır.
  - Oturumsuz açılan uygulama giriş ekranını gösterir. Oturum açıkken giriş ekranı açılırsa Karne'ye yönlenir.
- [ ] AC-7 — Oturum süreleri:
  - 15 dakikalık erişim süresi dolduğunda kullanıcı fark etmeden devam eder; oturum arka planda tazelenir.
  - Sayfa yenilense de oturum sürer.
  - 7 gün kullanılmayan oturum ile açılışından 30 gün geçen oturum sona erer; kullanıcı giriş ekranına döner.
  - Her sınır, sınırın bir an öncesi ve sonrası için sahte saatle doğrulanır.
- [ ] AC-8 — "Çıkış" sonrasında o oturumla hiçbir işlem yapılamaz ve kullanıcı giriş ekranındadır. Aynı kullanıcının başka bir oturumu çalışmayı sürdürür.
- [ ] AC-9 — Bir tazeleme kanıtı ikinci kez kullanıldığında o oturum tamamen iptal edilir: hem eski hem yeni kanıt reddedilir. Olay kaydedilir.
- [ ] AC-10 — Kiracı izolasyonu:
  - Kurum A oturumuyla yapılan hiçbir okuma Kurum B'nin kaydını döndürmez.
  - Kurum B'ye ait bir kayıt kimliğiyle istendiğinde yanıt, var olmayan bir kimliğin yanıtıyla birebir aynıdır (404).
  - Kurum bağlamı olmadan yapılan veri erişimi hata verir.
- [ ] AC-11 — Oturumun kurum ya da rol bilgisi istemcide değiştirilirse istek 401 alır, oturum kanıtı geçersiz sayılır. Kurum ve rol, kanıttaki değerden değil sunucunun doğruladığı değerden okunur.
- [ ] AC-12 — RBAC:
  - Dört rolün her biri Karne'yi okuyabilir.
  - Matriste yer almayan bir işlem dört rolün hepsine 403 döner ve yetki reddi olarak kaydedilir.
  - Matrisin her hücresi bir testle eşlenir.
- [ ] AC-13 — Şu olayların her biri zaman, kurum (biliniyorsa), kullanıcı (biliniyorsa) ve IP ile kaydedilir:
  - başarılı giriş, başarısız giriş, kilitlenme, IP sınırı aşımı,
  - çıkış, tazeleme kanıtının tekrar kullanılması, yetki reddi.

  Bir kaydı güncelleme ya da silme girişimi başarısız olur.
- [ ] AC-14 — Parola ve tazeleme kanıtı veritabanında ve uygulama loglarında düz metin olarak bulunmaz. Bir test, giriş sonrası veritabanını ve log çıktısını tarayarak bunu doğrular.
- [ ] AC-15 — Hazır veri:
  - Development ortamında iki kurum ve 8 kullanıcı yüklenir.
  - Parola yapılandırılmamışsa hazır veri yüklenmez ve açık bir mesaj yazılır.
  - Production ortamında hazır veri hiç yüklenmez.
- [ ] AC-16 — Giriş ekranı erişilebilirliği:
  - Etiketler görünürdür.
  - Hata ve kilit mesajları `role="alert"` ile duyurulur ve odak e-posta alanına döner.
  - Tab sırası e-posta → parola → "Giriş yap"; Enter formu gönderir.
  - 390 px genişlikte yatay kaydırma yoktur.
- [ ] AC-17 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir.
  - Her test adımı sıfırdan fazla test koşturur.
  - `Residue: clean (fast + full)`.
  - Yeni mimari kurallar (Tenancy dışından kurum filtresini atlatan erişim yok) bilinçli bir ihlalde kırmızıya düşer.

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
