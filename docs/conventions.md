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
- Node 24 LTS: `node:24`, npm; React 19, TypeScript 5 (strict), Vite.
- PostgreSQL 18 (`postgres:18`), Redis 8 (`redis:8`), k6 (`grafana/k6`).
- Test: xUnit v3, Shouldly, NetArchTest, Testcontainers; Vitest, React Testing Library.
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
- API hataları ProblemDetails (RFC 9457) ile döner; `type` sabit bir hata kodudur. Stack trace, SQL,
  iç tip adı ve başka kiracıya dair bilgi kullanıcıya hiçbir zaman sızmaz.
- Başka kiracının kaydı ve kullanıcının hiç göremeyeceği kayıt **404** döner (403 değil). Görebildiği
  ama değiştiremediği kayıt 403 döner.
- Loglar yapılandırılmıştır (OpenTelemetry); kişisel veri içermez, yalnız id'ler yazılır
  (`docs/security.md`).

## Data rules
- **Para:** `Money` değer nesnesi (`decimal` tutar + kurum para birimi). Veritabanında `numeric(18,2)`.
  `float`/`double` para için yasaktır. API para tutarını **string** olarak taşır (`"1840000.00"`). Önyüz
  parayla aritmetik yapmaz, yalnız biçimlendirir (bin ayracı, varsayılan kuruşsuz gösterim).
- Yuvarlama: `MidpointRounding.ToEven` yerine açıkça `AwayFromZero`, 2 basamak; dağıtım farkı son satıra (BR-9).
- **Dönem:** `Period` değer tipi, `YYYY-MM`. **Tarih:** `DateOnly`. **Zaman damgası:** UTC, `timestamptz`.
- **Saat:** yalnız `TimeProvider`'dan okunur. "Bugün" ve gecikme hesabı kurumun saat diliminde yapılır
  (varsayılan `Europe/Istanbul`).
- **Kimlik:** birincil anahtar UUIDv7. İnsan okur kimlikler (`TKF-YYYY-NNN`, `İŞ-NNN`) kurum başına
  sıralı üretilir ve ayrı sütunda tutulur.
- Her iş tablosu `tenant_id` taşır (`docs/architecture.md`, Forbidden dependencies 6).
- Salt-ekleme tablolar (QuoteRevision, TargetHistory, EventLog, onay kaydı) için güncelleme/silme uç
  noktası ya da repository metodu yazılmaz.

## Known traps
- Türkçe-I: tr-TR kültüründe `"i".ToUpper()` → `"İ"`. Tanımlayıcı, rol, e-posta, anahtar karşılaştırması `StringComparison.Ordinal`/`OrdinalIgnoreCase` ya da `ToUpperInvariant` ile yapılır — from bootstrap 2026-12-20
- `IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw` ve ham SQL tenant filtresini atlatır — yalnız Tenancy & Identity modülünde kullanılır — from bootstrap 2026-12-20
- tenant_id öneki olmayan Redis anahtarı kiracılar arası sızıntıdır — anahtarlar yalnız merkezî `CacheKeys` üreticisinden gelir (`tenant:{id}:…`) — from bootstrap 2026-12-20
- `DateTime.Now`/`UtcNow`/`DateTimeOffset.Now` testleri saate bağımlı kılar — saat yalnız `TimeProvider`'dan okunur — from bootstrap 2026-12-20

## Enforced by tooling
Walking skeleton kurulurken etkinleşir; o zamana kadar plan:
- C#: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, .NET analyzers.
- BannedApiAnalyzers: `DateTime.Now/UtcNow`, `DateTimeOffset.Now/UtcNow`, kültüre duyarlı
  `string.ToUpper()/ToLower()` yasak. Etkinleşince ilgili "Known traps" satırları buraya taşınır.
- Mimari kurallar: NetArchTest (`docs/architecture.md`, Forbidden dependencies).
- TypeScript `strict`, ESLint (`react/no-danger` hata), `tsc --noEmit`.
