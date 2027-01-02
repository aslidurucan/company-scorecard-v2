# ADR 0003 — Oturum modeli: kısa ömürlü JWT, dönen tazeleme çerezi ve her istekte oturum kontrolü

- Status: Accepted (aslidurucan, 2026-12-20)
- Date: 2026-12-20
- Revised: 2027-01-02 — girişte ve rol/erişim değişikliğinde işaretin sırası ADR-0006'dadır (yalnız bağlantı)

## Context
Spec 0002 şunları istiyor: 15 dakikalık erişim, fark edilmeden tazeleme, sayfa yenilense de süren oturum,
7 gün hareketsizlik ve 30 gün mutlak bitiş, aynı tarayıcının sekmelerinin tek oturum olması, çıkışın o
oturumu **anında** kapatması (AC-8) ve tazeleme kanıtının ikinci kullanımında oturumun tamamen iptali
(AC-9). Kurum ve rol, istemcinin söylediğinden değil sunucunun doğruladığı oturumdan gelmeli (AC-10).

## Decision
- **Erişim anahtarı:** HS256 imzalı JWT, 15 dakika; claim'ler `sub`, `tid`, `role`, `sid` (ad yok).
  Doğrulama `ClockSkew=0`, `ValidAlgorithms=[HS256]`, issuer/audience `scorecard`; saat `TimeProvider`'dan.
  Önyüz anahtarı yalnız bellekte tutar.
- **Her istekte oturum kontrolü:** `OnTokenValidated` olayında Redis'te `auth:session:{sid}` aranır; yoksa
  401. Redis'e ulaşılamazsa 503 (fail closed).
- **Tazeleme kanıtı:** 256 bit rastgele değer, `__Host-scorecard-refresh` çerezinde
  (`HttpOnly; Secure; SameSite=Strict; Path=/`). Veritabanında yalnız SHA-256 özeti tutulur. Her kullanımda
  döner. Döndürme tek bir koşullu güncellemedir (`… WHERE token_hash=@h AND used_at IS NULL`); 0 satır ve
  kanıt daha önce kullanılmışsa bu tekrar kullanımdır: oturum iptal edilir, olay yazılır. Tolerans süresi
  (grace window) yoktur.
- **Redis anahtarının ömrü:** TTL = min(7 gün, mutlak bitişe kalan süre). TTL yalnız temizlik içindir;
  bitiş kararı veritabanındaki zaman damgalarından verilir. Anahtar silinmişse tazeleme sırasında yalnız
  veritabanında aktif ve süresi dolmamış oturum için yeniden kurulur.
- **Çıkış:** önce Redis'teki anahtar silinir; başarısızsa 503 ve hiçbir şey yazılmaz. Sonra veritabanı
  iptali ve olay aynı işlemde; bu başarısızsa 503 ve çerez silinmez (istemci bunu çıkış saymaz). Commit'ten
  sonra anahtar bir kez daha silinir.
- **Sıra kuralı (iptal edilmiş oturum geri gelmez):** döndürme, oturum satırını `FOR UPDATE` ile tutarken ve
  commit'ten *önce* anahtarı yeniden kurar; iptal (çıkış, tekrar kullanım) anahtarı commit'ten *sonra* siler.
  İptal satırı beklediği için son sözü her zaman silme söyler.
- **CSRF:** refresh ve logout `X-Requested-With: scorecard` başlığı ister; çerez `SameSite=Strict`.
- **Sekmeler:** tazeleme sekmeler arasında Web Locks (`navigator.locks`) ile sıraya girer; yoksa sekme içi
  tek uçuş. Tazelemeyi bitiren sekme, yeni erişim anahtarını `BroadcastChannel('scorecard-auth')` ile aynı
  origin'deki sekmelere yayar; bekleyen sekme bu yayını alırsa kendi tazelemesini atlar. Yayın erişim
  anahtarını taşır; kanal yalnız aynı origin'de çalışır ve kalıcı değildir. Aynı origin'deki bir betik
  zaten çerezle tazeleyebileceği için yeni bir saldırı yüzeyi açmaz.

## Consequences
- Kazanç: çıkış ve tekrar kullanım anında etkili (AC-8, AC-9); kısa JWT ile her istekte veritabanına gidilmez.
- Kazanç: tazeleme kanıtı JavaScript'e görünmez; erişim anahtarı diske yazılmaz.
- Bedel: her istekte bir Redis çağrısı; Redis düşerse oturumlu istekler 503 alır.
- Bedel: yanıtı kaybolmuş bir tazelemenin yeniden denenmesi oturumu iptal eder (spec 7 bilinçli olarak katı).
- Bedel: HS256 tek anahtar; anahtar döndürmek en çok 15 dakikalık bir kesinti demektir (`kid` yok).

## Alternatives considered
- **Yalnız JWT (durumsuz):** çıkış ve tekrar kullanım ancak süre dolunca etkili olur; AC-8'i karşılamaz.
- **Sunucu oturumu + çerez (JWT yok):** mümkün, ama PublicQuote'un ayrı şeması ve ileride SSO için iç API'de
  taşıyıcı anahtarın (bearer) netliği tercih edildi; her istekte yine depo kontrolü gerekirdi.
- **Tazelemede tolerans süresi:** eşzamanlı sekme sorununu sunucuda yumuşatır ama çalınan kanıtın kısa bir
  süre geçerli kalmasına izin verir; Web Locks ile istemcide çözüldü.
- **ASP.NET Core Identity:** yalnız `PasswordHasher<T>` gerekiyor; tam Identity şeması ve UI bu dilim için fazla.

## Revisit triggers
- OIDC/SSO eklendiğinde (v2).
- Redis kesintileri oturumlu istekleri ölçülür biçimde etkilerse.
- Birden fazla API örneği ve anahtar döndürme ihtiyacı (`kid`, asimetrik imza).
