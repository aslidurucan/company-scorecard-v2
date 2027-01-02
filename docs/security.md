# Security

> Baseline rules agents must honor in every plan and review.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Geliştirmede `dotnet user-secrets` ya da `.env`; ortamlar arası konfigürasyon ayrı dosyalarda tutulur.
  Üretim değerleri yalnız ortam değişkenlerinden ya da secret store'dan gelir.

## Input & output
- Her komut ve sorgu pipeline'ın doğrulama adımından geçer; geçersiz girdi ProblemDetails (400) ile
  reddedilir. Doğrulama sınırda yapılır, domain ayrıca kendi değişmezlerini korur.
- Veritabanı erişimi yalnız EF Core / parametreli sorgularla yapılır; string birleştirerek SQL kurulmaz.
- **Excel içe aktarımı (hassas alan):** yalnız `.xlsx`; boyut ve satır sınırı vardır. Hücre içeriği
  doğrulanır. `=`, `+`, `-`, `@`, sekme veya satır başı ile başlayan hücreler formül olarak değil metin
  olarak alınır. Dışa yazılan her hücrede de aynı kaçış uygulanır. Hatalı satırlar raporlanır, sessizce atlanmaz.
- Önyüz: React'in varsayılan kaçışı kullanılır; `dangerouslySetInnerHTML` yasaktır (ESLint `@eslint-react/dom-no-dangerously-set-innerhtml`, hata).
- Güvenlik başlıkları zorunludur: CSP, HSTS, `X-Content-Type-Options: nosniff`,
  `frame-ancestors 'none'`, `Referrer-Policy`. Her yerde TLS kullanılır.
- Hata yanıtları stack trace, SQL, iç tip adı ya da başka kiracıya dair bilgi içermez (`docs/conventions.md`).
- **Kişisel veri (KVKK):** kullanıcı ve müşteri iletişim bilgileri (ad, e-posta, telefon) kişisel veridir.
  Uygulama loglarına, izlere ve EventLog'a yazılmaz, yalnız id yazılır. Public uç kaydındaki IP adresi
  brief gereği EventLog'da tutulur. Saklama süresi açık bir karardır (`specs/backlog.md`).
  Giriş olaylarında kullanıcı bilinmiyorsa alan boş kalır; e-posta ya da ondan türetilmiş bir değer (özet dahil)
  yazılmaz. Kısa ömürlü Redis throttle anahtarlarındaki e-posta özeti log sayılmaz (spec 0002).

## AuthN / AuthZ
- **Kimlik (spec 0002, ADR-0003):** e-posta + parola; parolalar ASP.NET Core `PasswordHasher` (PBKDF2) ile
  saklanır. ASP.NET Core Identity'nin tamamı kullanılmaz.
  - Erişim JWT'si 15 dakika geçerlidir; HS256, `ClockSkew` sıfır, süre uygulamanın `TimeProvider`'ıyla doğrulanır.
    İmzalama anahtarı ortamdan gelir (`Auth__SigningKey`, en az 32 bayt); yoksa API açılmaz.
  - Yenileme token'ı her kullanımda döndürülür; ikinci kullanımı oturumu tamamen iptal eder.
    `__Host-scorecard-refresh` çerezinde (HttpOnly, Secure, SameSite=Strict, Path=/) tutulur;
    veritabanında yalnız SHA-256 özeti saklanır. Refresh ve logout `X-Requested-With: scorecard` başlığı ister.
  - Her oturumlu istekte JWT'deki `sid` Redis'te aranır; çıkış ve iptal anında etkilidir.
  - Girişte IP (dakikada 10 deneme) ve hesap bazlı (15 dakikada 5 hata → 15 dakika kilit) sınır vardır.
    Kayıtlı olmayan e-posta aynı adımlardan geçer.
  - Giriş ucunda boş ya da eksik alan 400 değil, hatalı parolayla aynı 401 yanıtını alır (kullanıcı varlığı sızmaz).
  - **Fail closed:** Redis ya da PostgreSQL'e ulaşılamazsa giriş ve oturumlu istekler 503 alır; kontrolsüz
    giriş ve oturum yoktur. Çıkış başarısızsa çerez silinmez.
  - `X-Forwarded-For` yalnız `Network:TrustedProxyNetwork` ağından (compose ağı) kabul edilir.
- **Varsayılan ret:** her uç kimlik doğrulama ve yetki ister (`FallbackPolicy`, spec 0002); açık uçlar yalnız
  `POST /api/auth/login`, `/api/auth/refresh`, `/api/auth/logout` (bu ikisi çerezle doğrulanır), `POST /api/invitations/preview` ve `/api/invitations/accept` (davet bağlantısıyla doğrulanır; spec 0008), `POST /api/password-resets/preview` ve `/api/password-resets/complete` (parola bağlantısıyla; spec 0011) ve PublicQuote'tur. Kalıcı istisna: `GET /health` (yalnız `Healthy`/`Unhealthy` döner, veri ve iç ayrıntı taşımaz; konteyner ve yük dengeleyici kontrolü için).
- **Yetki, pipeline'da zorunludur (spec 0003, ADR-0004):** her Mediator isteği tam olarak bir erişim
  özniteliği taşır: `[RequiresPermission(<izin>)]` ya da `[AnonymousRequest]` (yalnız Login, Refresh,
  Logout, `PreviewInvitationQuery`, `AcceptInvitationCommand`, `PreviewPasswordResetQuery`, `CompletePasswordResetCommand`). `AuthorizationBehavior` özniteliksiz isteği reddeder (fail closed) ve izni olmayan rolü handler
  çalışmadan durdurur. Sıra: oturum (401) → rol yetkisi (403) → kurum (404).
- **Kurum sınırı:** her `ITenantOwned` varlıkta EF global filtresi; kurum bağlamı olmadan sorgu çalışmaz
  (`TenantContextMissingException`, 500, iç ayrıntı yok). Yazmada `OrganizationId` concurrency token'dır ve
  `SaveChanges` koruması başka kurumun kaydını yazmayı ve kurum taşımayı reddeder.
- **403 / 404 kuralı:**
  - İşlev düzeyinde ret → 403 `urn:scorecard:authz:forbidden` ("Yetki yok"). Yanıt geneldir; istenen kayıt
    var olsa da olmasa da, başka kurumda olsa da aynıdır.
  - Başka kurumun kaydı, var olmayan kayıt ve biçimi bozuk kimlik → aynı 404 `urn:scorecard:not-found`
    ("Bulunamadı"); durum, gövde ve başlıklar bayt bayt eşittir (`traceId` yok).
  - Rolün işleve yetkisi var ama kayda yoksa (ör. Satış'ın başkasının teklifi) yanıt yine 404'tür.
- **RBAC matrisi (v1):** izinler koddaki tek bir matristen (`RolePermissions`) türer ve oturum profiliyle
  istemciye gider; istemci yalnız menüyü süzer, karar sunucudadır.

| Rol | Teklif | İş / Gelir | Gider | Hedef | Karne | Ayarlar / Kullanıcılar |
|---|---|---|---|---|---|---|
| Sahip | tümü | tümü | tümü | yaz | tümü | okuma + yazma |
| Satış | kendi teklifleri (okuma + yazma) | okuma | — | — | okuma | — |
| Finans | okuma | tahsilat işler | tümü | — | okuma | — |
| Görüntüleyici | — | — | — | — | okuma | — |

  "—" erişim yok demektir. Matris bir izin listesidir: içine eklenen her hücre kendi mini-spec'ini
  ister (`docs/testing.md`, Lists that grow).
  Kullanıcı yönetimi yazma izninin kodu `users.write`'tır ve yalnız Sahip'tedir (spec 0010); davet uçları onu ister (spec 0008).
  Teklif yazma izninin kodu `quotes.write`'tır (spec 0005). Satış'ın "kendi teklifleri" sınırını izin değil,
  kayıt kuralı uygular (spec 0004): `Scorecard.Application.Quotes.QuoteAccess`. `IQuoteStore`'un her okuma yöntemi onu
  zorunlu parametre alır; Sahip ve Finans dışındaki her rol yalnız kendi tekliflerini görür (fail closed). Sorumlu
  listesi de oradan gelir: Satış başka kullanıcının adını almaz.
  Sonuçlandırma da `quotes.write` ister. İşi açmak kazanmanın sonucudur, ayrı izni yoktur (spec 0006). `jobs.read` olan her rol
  kurumun bütün işlerini görür; işin sorumlu adı ve kaynak teklifi ise yalnız o teklifi görebilen oturuma döner (`IQuoteReferences`,
  kuralı `QuoteAccess`'ten alır). Satış'a başkasının işinde ikisi de boş gelir.
  Sahip rol değiştirince ya da erişimi kapatınca kişinin bütün oturumları o anda kapanır; oturum deposu yoksa 503, değişiklik yok
  (spec 0009, ADR-0006). Devre dışı hesabın girişi hatalı parolayla aynı yanıtı alır. Kimse kendi rolünü ve erişimini değiştiremez.
- **Public teklif bağlantısı (hassas alan):** en az 128-bit kriptografik rastgele token; veritabanında
  yalnız SHA-256 özeti saklanır. Token tek teklife bağlıdır ve süreyle sınırlıdır (varsayılan 21 gün).
  Görüntüleme ve onay, IP ve zaman damgasıyla EventLog'a yazılır. Onay, tutar ve revizyon özetini
  yeniden gösterir; onay kaydı değiştirilemez. PublicQuote iç API'nin JWT şemasını tanımaz.
- **Davet bağlantısı (hassas alan, spec 0008, ADR-0005):** 256 bit rastgele token, veritabanında yalnız SHA-256
  özeti; 7 gün geçerli, tek kullanımlık. Adreste `#`'ten sonra durur, sunucuya yalnız istek gövdesinde gelir ve
  hiçbir kayda yazılmaz. Geçersizliğin nedeni söylenmez. İki açık uç IP başına ortak sayaçla sınırlıdır; Redis
  yoksa 503. Kurumu yalnız sunucudaki işletmeci komutu açar, hiçbir uç açamaz.
- **Parola yenileme bağlantısı (hassas alan, spec 0011, ADR-0007):** davet bağlantısı gibidir; 24 saat, ayrı
  IP sayacı. Sahip başkası için, tek Sahip için işletmeci komutu üretir. Yeni parola oturumları ve
  hesap kilidini aynı işlemde bitirir; Redis yoksa 503, parola değişmez. Rol ya da erişim değişince bağlantı iptal olur.
- **Rate limiting:** public uçlarda IP ve token bazlı sıkı limit (aşımda 429), girişte brute force eşiği,
  iç API'de kullanıcı bazlı adil kullanım limiti. Eşik değerleri konfigürasyondadır; pilotla kalibre
  edilir (`specs/backlog.md`).
- Güvenlik olayları (başarısız giriş, yetki ihlali denemesi, public uç anomalisi) EventLog'a yazılır.
- **Ret ve "bulunamadı" kaydı (spec 0003):** her 403 `AccessDenied`, tek kayıt isteyip 404 alan her istek
  `RecordNotFound` olarak yazılır: zaman, IP, kurum, kullanıcı (id), rol ve `Detail`
  `function=<izin> role=<kod> record=<guid|invalid|->`. Biçimi bozuk kimlik metni yazılmaz (`invalid`);
  ad, e-posta, serbest metin ve kaydın içeriği girmez. Kayıt ayrı bir iş biriminde (yeni DI kapsamı)
  yazılır; başarısız isteğin bekleyen değişiklikleri yazılmaz. Kayıt yazılamazsa yanıt 503
  `urn:scorecard:unavailable`'dır (fail closed).

## Dependencies
- Yeni bir paket, planın dosya listesinde adı ve sürümüyle geçer; plan onayı paketin onayıdır.
- Lisans MIT, Apache-2.0, BSD, ISC veya PostgreSQL License olmalıdır (PostgreSQL License: ADR-0002). Ticari, GPL, AGPL ya da kaynağı belirsiz lisans bir ADR
  gerektirir.
- Paket son 12 ayda sürüm çıkarmış olmalıdır. Aynı işi gören bir paket zaten varsa ikincisi eklenmez.
- Tam profilde `dotnet list package --vulnerable --include-transitive` ve `npm audit --audit-level=high`
  koşar; bulgu check'i kırmızıya düşürür.

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
