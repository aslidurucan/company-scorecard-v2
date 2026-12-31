# Conventions

> Bootstrap 2026-12-20'de dolduruldu. Buradaki her kural ya araçla zorlanır (tercih edilen) ya da
> review'da kontrol edilir.

## Language
- Chat language (interviews, sessions): Türkçe (tr)
- Document language (docs/, specs, plans, ADRs, review and verify reports): Türkçe (tr)
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, branch names, commit messages: İngilizce.
- Agent messages (handoff summaries, refusals, `Next:` lines): chat language; command names, file
  paths and protocol fields verbatim.
- Kullanıcı arayüzü metinleri: Türkçe (tr-TR). Metinler bileşenlere gömülmez, tek bir metin
  kaynağından gelir.

## Language & framework versions
Araç zinciri yerel kurulum değil, **Docker imajlarıdır**; bu makinede yalnız Docker gerekir
(`scripts/check.conf` `requires` satırları). Sürümler imaj etiketiyle sabitlenir.
- .NET 10 SDK (LTS): `mcr.microsoft.com/dotnet/sdk:10.0`, C# 14, ASP.NET Core 10, EF Core 10 + Npgsql.
- Node 24 LTS: `node:24`, npm; React 19, TypeScript 6 (strict), Vite.
- PostgreSQL 18 (`postgres:18`), Redis 8 (`redis:8`), k6 (`grafana/k6`).
- Test: xUnit v3 (`xunit.v3.mtp-off`, VSTest modu), Shouldly, ArchUnitNET, Testcontainers; Vitest, React Testing Library.
- CQRS: `Mediator` (MIT, kaynak üreteci). MediatR ve FluentAssertions kullanılmaz (ticari lisans).
- Patch sürümleri walking skeleton'da `global.json`, `Directory.Packages.props` (merkezî paket
  yönetimi) ve `package-lock.json` ile kilitlenir.

## Naming
- Kod İngilizcedir ve `docs/domain.md` sözlüğünün EN karşılığını kullanır: `Quote`, `QuoteRevision`,
  `Job`, `RevenueLine`, `Collection`, `Target`, `Expense`, `Scorecard`, `Organization` (tenant).
  Sözlükte olmayan bir terim için önce sözlüğe satır eklenir.
- C#: .NET adlandırma kuralları; namespace `Scorecard.<Layer>.<Module>`. Komutlar emir kipinde
  (`OpenQuote`, `AddRevision`, `CloseQuote`, `RecordCollection`, `UpdateTarget`), sorgular isim
  (`GetScorecard`, `GetPipeline`, `GetRevenuePlan`).
- Testler: `<Unit>_<Scenario>_<Expected>`; iş kuralı testinin adında ya da trait'inde kural numarası
  (`BR-12`) geçer. Entegrasyon testleri `[Trait("Category", "Integration")]` taşır.
- TypeScript: bileşen dosyaları `PascalCase.tsx`, diğerleri `camelCase.ts`; test dosyası `*.test.tsx`.
- Branch ve commit: `docs/git.md`.

## Error handling
- Beklenen iş hataları (`BR-n` ihlali, bulunamadı, yetkisiz) `Result<T>` ile döner; istisnalar yalnız
  programlama hataları ve altyapı arızaları içindir. Domain istisna fırlatarak akış kontrolü yapmaz.
  - İstisna (spec 0003, ADR-0004): yetki hattının işlev düzeyindeki reddi `ForbiddenException`, tek kayıt
    isteyen sorgunun "bulunamadı" yanıtı `NotFoundException` ile taşınır; ikisini yalnız
    `AccessProblemHandler` yanıta çevirir ve olay kaydına yazar. Diğer iş hataları `Result<T>` ile döner.
- API hataları ProblemDetails (RFC 9457) ile döner; `type` sabit bir hata kodudur. Stack trace, SQL,
  iç tip adı ve başka kiracıya dair bilgi kullanıcıya hiçbir zaman sızmaz.
- Rolün hiç yetkisi olmayan işlev **403** döner; kayıt var mı bakılmaz. İşleve yetkisi olan kullanıcı için
  başka kiracının kaydı ve hiç göremeyeceği kayıt **404** döner (403 değil). Görebildiği ama değiştiremediği
  kayıt 403 döner. Ayrıntı: `docs/security.md`, 403 / 404 kuralı.
- Loglar yapılandırılmıştır (OpenTelemetry); kişisel veri içermez, yalnız id'ler yazılır
  (`docs/security.md`).

## Data rules
- **Para:** `Money` değer nesnesi (`decimal` tutar + kurum para birimi). Veritabanında `numeric(18,2)`.
  `float`/`double` para için yasaktır. API para tutarını **string** olarak taşır (`"1840000.00"`). Önyüz
  parayla aritmetik yapmaz, yalnız biçimlendirir (bin ayracı, varsayılan kuruşsuz gösterim).
- Yuvarlama: `MidpointRounding.ToEven` yerine açıkça `AwayFromZero`, 2 basamak; dağıtım farkı son satıra (BR-9).
- **Dönem:** `Period` değer tipi, `YYYY-MM`; veritabanında ayın ilk günü (`date`, `CHECK` ile). **Tarih:** `DateOnly`. **Zaman damgası:** UTC, `timestamptz`.
- **Saat:** yalnız `TimeProvider`'dan okunur. "Bugün" ve gecikme hesabı kurumun saat diliminde yapılır
  (varsayılan `Europe/Istanbul`).
- **Kimlik:** birincil anahtar UUIDv7. İnsan okur kimlikler (`TKF-YYYY-NNN`, `İŞ-NNN`) kurum başına
  sıralı üretilir ve ayrı sütunda tutulur.
- Her iş tablosu `tenant_id` taşır (`docs/architecture.md`, Forbidden dependencies 6).
- Salt-ekleme tablolar (QuoteRevision, TargetHistory, EventLog, onay kaydı) için güncelleme/silme uç
  noktası ya da repository metodu yazılmaz.
  - İstisna (spec 0004): `quote_revisions` satırı yalnız teklif TASLAK iken güncellenebilir; bunu veritabanı
    tetikleyicisi (`quote_revisions_guard`) de korur. Silme ve `TRUNCATE` her zaman reddedilir.

## Known traps
- Spec ve plan alanı `Sensitive area:` İngilizce `none`/`n/a` almalı; Türkçe "yok" hassas okunur (fail closed) ve gate auto onayı reddeder — from spec 0001, 2026-12-20
- `IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw` ve ham SQL tenant filtresini atlatır — yalnız Tenancy & Identity modülünde kullanılır — from bootstrap 2026-12-20
- EF global filtresindeki kurum değeri sorgu anında `ITenantContext`'ten okunur, model kurulurken değil; bağlam yoksa sorgu `TenantContextMissingException` ile durur. Filtreyi bir alana kopyalamak ya da sabitlemek kurum sınırını kırar — from spec 0003, 2026-12-21
- Kurumlar arası okuma yalnız `Scorecard.Infrastructure.Identity`'de `IgnoreQueryFilters()` ile yapılır; bağlamsız yazma yalnız oradaki `TenantSystemScope.Begin()` içinde. Sistem kapsamı filtreyi açmaz (mimari test) — from spec 0003, 2026-12-21
- Yeni bir Mediator isteği tam olarak bir erişim özniteliği ister (`[RequiresPermission]` ya da `[AnonymousRequest]`); özniteliksiz istek derlenir ama ilk çağrıda reddedilir, `RequestPermissionRulesTests` ve `PermissionMatrixTests` kırmızıya düşer — from spec 0003, 2026-12-21
- Mediator stream istekleri `IPipelineBehavior`'dan geçmez; `IStreamPipelineBehavior` ile yetki adımı yazılmadan `IStream*` kullanılmaz (`RequestPermissionRulesTests`) — from spec 0003, 2026-12-24
- tenant_id öneki olmayan Redis anahtarı kiracılar arası sızıntıdır — anahtarlar yalnız merkezî `CacheKeys` üreticisinden gelir (`tenant:{id}:…`) — from bootstrap 2026-12-20
  - İstisna: giriş ve oturum anahtarları doğası gereği kiracısızdır ve yalnız `auth:` önekiyle (`auth:session:`, `auth:attempt:` (bütçe), `auth:fail:` (gerçek hatalar), `auth:lock:`, `auth:ip:`, `auth:invite-ip:`) `CacheKeys`'ten gelir; kiracı verisi taşımazlar — from spec 0002, 2026-12-20
- ASP.NET Core 10'da `ForwardedHeadersOptions.KnownNetworks` obsolete'tir (TreatWarningsAsErrors derlemeyi kırar); `KnownIPNetworks` kullanılır — from spec 0002, 2026-12-20
- JwtBearer `ClockSkew` varsayılanı 5 dakikadır: 15 dakikalık anahtar 20 dakika yaşar. `TimeSpan.Zero` verilir. IdentityModel 8.19.2'de `TokenValidationParameters.TimeProvider` public değildir; süre `LifetimeValidator` ile `TimeProvider`'dan doğrulanır (plan 0002, A-2) — from spec 0002, 2026-12-20
- Sıra numarası ve tekil unvan satır kilidiyle değil tekil dizinle korunur: komut `IUnitOfWork.ExecuteWithRetryAsync` içinde çalışır, çakışmada iş temiz bir izleyiciyle baştan koşar. İş, dışarıda okunmuş bir varlığı kullanırsa ya da kendisi yan etki üretirse yeniden deneme onu bozar — from spec 0004, 2026-12-26
- Teklifi değiştiren her komut önce `quotes` satırını `SaveAsync` ile kaydeder, revizyona ondan sonra dokunur. İkisi tek kayda girerse EF revizyonu önce yazabilir; yarışan istek 409 yerine başka bir hata alır (plan 0004, A-1) — from spec 0004, 2026-12-26
- `const` ile modüller arası bağımlılık derlemede değere dönüşür, mimari testi görmez; paylaşılan sınır `Contracts` altında durur (ör. `CustomerTitles.MaxLength`) — from spec 0004, 2026-12-26
- Her tekil dizinin çakışması aynı anlama gelmez: sıra numarası (`JobNumberIndex`) yeniden denenir, teklif başına tek iş (`JobQuoteIndex`) yeniden denenmez ve 409 olur. Yeni bir tekil dizin eklenince anlamı `ScorecardDbContext`'te seçilir — from spec 0006, 2026-12-27
- `QuoteStatuses.Open` ve `Closed` listeleri açık hattın tanımıdır: teklif sayan ya da toplayan her sorgu durumu süzer, yoksa kapanan teklif açık toplama girer — from spec 0006, 2026-12-27
- Bir efektin verdiği odak testte `waitFor` ile beklenir; `findBy…` yalnız öğenin DOM'a girdiğini gösterir, hemen ardından odağa bakan test yavaş CI'da düşer (plan 0010, A-5) — from spec 0008, 2026-12-31

## Enforced by tooling
Spec 0001 (walking skeleton) ile etkin; `./scripts/check --fast` hepsini koşar:
- C#: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, .NET analyzers.
- BannedApiAnalyzers (`BannedSymbols.txt`, derleme hatası): `DateTime.Now/UtcNow/Today`, `DateTimeOffset.Now/UtcNow`, kültüre duyarlı
  parametresiz `string.ToUpper()/ToLower()` yasak. Saat yalnız `TimeProvider`dan okunur (testler saate bağımlı olmaz); Türkçe-I: tr-TR kültüründe `"i".ToUpper()` → `"İ"`, tanımlayıcı, rol, e-posta, anahtar karşılaştırması `StringComparison.Ordinal`/`OrdinalIgnoreCase` ya da `ToUpperInvariant` ile yapılır (Known traps 1 ve 4, spec 0001 ile buraya taşındı).
- Mimari kurallar: ArchUnitNET (`docs/architecture.md`, Forbidden dependencies 1 ve 2; diğerleri ilgili modüllerle gelir).
- TypeScript `strict`, ESLint (`@eslint-react/dom-no-dangerously-set-innerhtml` hata), `tsc --noEmit`.
