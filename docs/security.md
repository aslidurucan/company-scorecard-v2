# Security

> Bootstrap 2026-12-20'de, brief §9 ve bootstrap röportajından dolduruldu. Baseline rules agents
> must honor in every plan and review.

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

## AuthN / AuthZ
- **Kimlik:** ASP.NET Core Identity ile e-posta + parola (güçlü hash); Google ve Microsoft OIDC.
  Erişim JWT'si 15 dakika geçerlidir. Yenileme token'ı her kullanımda döndürülür, httpOnly + Secure +
  SameSite çerezde tutulur, veritabanında özeti saklanır. Girişte IP ve hesap bazlı rate limit ile hesap
  kilidi vardır. SSO v2'dedir.
- **Varsayılan ret:** her uç kimlik doğrulama ve yetki ister; açık uç yalnız giriş ve PublicQuote'tur. Kalıcı istisna: `GET /health` (yalnız `Healthy`/`Unhealthy` döner, veri ve iç ayrıntı taşımaz; konteyner ve yük dengeleyici kontrolü için).
- **Yetki, pipeline'da zorunludur:** her komut ve sorgu RBAC ve tenant bağlamı adımından geçer. Tenant
  bağlamı olmadan sorgu çalışmaz (EF global filtre). Başka kiracının kaydı **404** döner.
- **RBAC matrisi (v1):**

| Rol | Teklif | İş / Gelir | Gider | Hedef | Karne |
|---|---|---|---|---|---|
| Sahip | tümü | tümü | tümü | yaz | tümü |
| Satış | kendi teklifleri (okuma + yazma) | okuma | — | — | okuma |
| Finans | okuma | tahsilat işler | tümü | — | okuma |
| Görüntüleyici | — | — | — | — | okuma |

  "—" erişim yok demektir. Matris bir izin listesidir: içine eklenen her hücre kendi mini-spec'ini
  ister (`docs/testing.md`, Lists that grow).
- **Public teklif bağlantısı (hassas alan):** en az 128-bit kriptografik rastgele token; veritabanında
  yalnız SHA-256 özeti saklanır. Token tek teklife bağlıdır ve süreyle sınırlıdır (varsayılan 21 gün).
  Görüntüleme ve onay, IP ve zaman damgasıyla EventLog'a yazılır. Onay, tutar ve revizyon özetini
  yeniden gösterir; onay kaydı değiştirilemez. PublicQuote iç API'nin JWT şemasını tanımaz.
- **Rate limiting:** public uçlarda IP ve token bazlı sıkı limit (aşımda 429), girişte brute force eşiği,
  iç API'de kullanıcı bazlı adil kullanım limiti. Eşik değerleri konfigürasyondadır; pilotla kalibre
  edilir (`specs/backlog.md`).
- Güvenlik olayları (başarısız giriş, yetki ihlali denemesi, public uç anomalisi) EventLog'a yazılır.

## Dependencies
- Yeni bir paket, planın dosya listesinde adı ve sürümüyle geçer; plan onayı paketin onayıdır.
- Lisans MIT, Apache-2.0, BSD veya ISC olmalıdır. Ticari, GPL, AGPL ya da kaynağı belirsiz lisans bir ADR
  gerektirir.
- Paket son 12 ayda sürüm çıkarmış olmalıdır. Aynı işi gören bir paket zaten varsa ikincisi eklenmez.
- Tam profilde `dotnet list package --vulnerable --include-transitive` ve `npm audit --audit-level=high`
  koşar; bulgu check'i kırmızıya düşürür.

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
