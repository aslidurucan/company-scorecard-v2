# Architecture

> Bootstrap 2026-12-20'de dolduruldu. Gerekçe: `docs/decisions/0001-modular-monolith-clean-architecture.md`.

## System overview
Şirket Karnesi tek veritabanlı, satır bazlı izolasyonlu, çok kiracılı bir SaaS'tır. Backend tek
dağıtılabilir birim olan bir **modüler monolittir** (.NET 10, ASP.NET Core). İçinde Clean Architecture
katmanları (Domain → Application → Infrastructure → Api) ve Application katmanında CQRS bulunur.
Önyüz ayrı bir React 19 + TypeScript SPA'dır ve yalnız Api'nin HTTP kontratını kullanır. Veri
PostgreSQL 18'de, karne önbelleği Redis 8'de tutulur; izler ve metrikler OpenTelemetry ile Grafana'ya
gider. Gerekçe: kurum başına en çok 10 kullanıcı ve yılda 2.000 teklif hedefi mikroservisi haklı
çıkarmıyor; modül sınırları ise ileride ayırmayı mümkün kılıyor (ADR-0001).

**Planlanan yerleşim** (walking skeleton oluşturur):
```
src/backend/  Scorecard.Domain · Scorecard.Application · Scorecard.Infrastructure ·
              Scorecard.Api (iç API host'u) · Scorecard.PublicQuote (public yüzey modülü)
src/frontend/ React SPA (Vite)
tests/        Scorecard.UnitTests · Scorecard.ArchitectureTests · Scorecard.IntegrationTests
load/         k6 senaryoları
```
Her katman projesinin içinde modüller klasör/namespace ile ayrılır: `Scorecard.<Layer>.<Module>`.

**Pipeline:** her komut ve sorgu şu davranış zincirinden geçer: doğrulama → yetki (RBAC) → tenant
bağlamı → telemetri → (yalnız sorgularda) önbellek. Yazan komutlar etkiledikleri dönemin önbellek
anahtarlarını düşürür.
- *Spec 0003 ile etkin:* yetki adımı `AuthorizationBehavior` (Mediator `PipelineBehaviors`): erişim
  özniteliği olmayan istek reddedilir, izni olmayan rol handler'a ulaşmaz (ADR-0004). Tenant bağlamı ayrı
  bir davranış değildir: EF global filtresi `ITenantContext`'i her sorguda okur, `SaveChanges` koruması
  her yazımda. Ret ve "bulunamadı" yanıtlarını Api'deki `AccessProblemHandler` yazar ve kaydeder.

## Modules / components and ownership

| Module | Single responsibility | Owns |
|---|---|---|
| Tenancy & Identity | Kurum, kullanıcı, rol, giriş, tenant çözümleme (alt alan adı veya JWT claim'i) | Organization, User, kimlik bilgileri, yenileme token'ları |
| | *Spec 0002 yerleşimi:* Domain `Identity/` (Email, Role, Session, LoginThrottlePolicy) · Application `Identity/` (Login, Refresh, Logout; portlar `Ports.cs`) · Infrastructure `Identity/` (parola, JWT, oturum deposu, Redis throttle, hazır veri) ve `Persistence/` · Api `Auth/` (uçlar, `sid` kontrolü). Kurumlar arası e-posta araması yalnız bu modüldedir. *Spec 0003 yerleşimi:* Domain `Common/ITenantOwned`, `Identity/Permission`, `Identity/RolePermissions` (matrisin tek kaynağı) · Application `Common/Access.cs` (öznitelikler, istisnalar), `Common/AuthorizationBehavior`, `Common/ITenantContext`, `Identity/Users.cs` · Infrastructure `Identity/TenantContext`, `Identity/TenantSystemScope` (scoped; yalnız yazma korumasını gevşetir), `Persistence/ScorecardDbContext` (filtre ve `SaveChanges` koruması) · Api `Access/AccessProblemHandler`, `Users/UserEndpoints`. *Spec 0008 yerleşimi (ADR-0005):* Domain `Identity/Invitation`, `PasswordRule`, `PersonName` · Application `Identity/Invitations`, `AcceptInvitation`, `OrganizationOpening` · Infrastructure `Identity/InvitationStore`, `SecretToken` · Api `Invitations/InvitationEndpoints`, `Operations/OperatorCommand` (kurum açma; web sunucusu olmadan). *Spec 0009 yerleşimi (ADR-0006):* Application `Identity/UserAdministration` (rol ve erişim değişikliğinin tek yolu), port `IUserAccess` · Infrastructure `Identity/UserAccess` (kullanıcı satırı kilitleri). *Spec 0011 yerleşimi (ADR-0007):* Domain `Identity/PasswordReset` · Application `Identity/PasswordResets`, `CompletePasswordReset`, `OwnerPasswordReset` · Infrastructure `Identity/PasswordResetStore` · Api `PasswordResets/PasswordResetEndpoints`. "(devre dışı)" eki yalnız `OrganizationMember.Label`'dan gelir. | Session, RefreshToken, Invitation, PasswordReset; Redis `auth:` anahtarları |
| Customers | Hafif müşteri kartı. *Spec 0004 yerleşimi:* Domain `Customers/Customer` (unvan normalleştirme tek yerde) · Application `Customers/Contracts/ICustomerCatalog`, `Customers/SearchCustomers` · Infrastructure `Customers/CustomerCatalog` · Api `Customers/CustomerEndpoints`. | Customer |
| Quotes | Teklif yaşam döngüsü ve revizyon zinciri; public bağlantı token'ı üretimi. *Spec 0004 yerleşimi:* Domain `Quotes/` (geçişler, revizyon, tutar sınırları) · Application `Quotes/` (dört komut, üç sorgu; `QuoteAccess` görünürlük, `Ports.cs`) · Infrastructure `Quotes/QuoteStore` · Api `Quotes/QuoteEndpoints`. Müşteri, kullanıcı ve olay kaydına yalnız `ICustomerCatalog`, `IOrganizationMembers` ve `IBusinessEventLog` kontratlarıyla ulaşır. | Quote, QuoteRevision, PublicQuoteLink |
| Jobs & Revenue | İş, dağıtım şablonu, gelir planı satırları, tahsilat. *Spec 0006 yerleşimi:* Domain `Jobs/` (`RevenuePlan` BR-9'un tek yeri, `Job`, `RevenueLine`) · Application `Jobs/` (iki sorgu, `RevenuePlanner`, `OpenJobOnQuoteWon`; kontratlar `IRevenuePlanner`, `IJobDirectory`) · Infrastructure `Jobs/JobStore` · Api `Jobs/JobEndpoints`. Teklife yalnız `IQuoteReferences` ile ulaşır. | Job, RevenueLine |
| Expenses | Gider ve tekrar kuralları | Expense, gider kategorileri |
| Targets | Ay hedefleri ve sürüm tarihçesi | Target, TargetHistory |
| Scorecard | Karne sorguları ve projeksiyon (yalnız okur) | Hiçbir veri; önbellek girdileri |
| Import | Excel'den müşteri, açık teklif ve gider aktarımı | İçe aktarım işleri ve sonuç raporları |
| Audit | EventLog yazımı ve okunması | EventLog |
| PublicQuote | Token'lı anonim teklif görüntüleme ve onay uçları | Hiçbir veri; Quotes'un public kontratını çağırır |

## Communication rules
- Modüller arası çağrı yalnız hedef modülün Application katmanındaki **public kontratı** (komut, sorgu,
  kontrat arayüzü) ile yapılır; süreç içi ve senkrondur.
- Zincir geçişleri (teklif KAZANILDI → İş ve gelir satırları) süreç içi **domain event** ile ve **aynı
  veritabanı işleminde** akar; ya hepsi yazılır ya hiçbiri. v1'de outbox, kuyruk ya da mesaj aracısı yoktur.
  - *Spec 0006 ile etkin:* `WinQuote`, `QuoteWon` verisini `Quotes/Contracts/IQuoteWonHandler`'a verir; işi Jobs modülü açar, kaydı komutun iş birimi yapar. Mediator bildirimi kullanılmaz: yetki adımından geçmez ve işleyicisi yoksa sessizce kaybolur.
- EventLog kaydı, durumu değiştiren işlemle aynı veritabanı işleminde yazılır.
- Önyüz yalnız Api'yi çağırır. Public onay sayfası yalnız PublicQuote uçlarını çağırır.
- Dış servisler (e-posta, OIDC sağlayıcıları) yalnız Infrastructure üzerinden ve arayüz arkasından çağrılır;
  testlerde stub'lanır.

## Forbidden dependencies (make them testable)
Mimari testleri (ArchUnitNET, `tests/Scorecard.ArchitectureTests`, fast profil) bunları doğrular:
1. **Domain** hiçbir çerçeveye bağlanmaz: `Microsoft.EntityFrameworkCore*`, `Microsoft.AspNetCore*`,
   `StackExchange.Redis`, `Npgsql*`, `Mediator*` referansı yoktur.
2. **Application**, Infrastructure, Api ve PublicQuote'a bağlanmaz.
3. Bir modül başka modülün iç tiplerine (`*.Internal`, entity'ler, DbSet'ler, tablolar) erişmez; yalnız
   public kontratını kullanır.
   - *Spec 0004 ile etkin* (`ForbiddenDependencyTests.Modules_UseOnlyEachOthersContracts`): Quotes, Customers, Identity ve
     Jobs (spec 0006) birbirinin yalnız `Contracts` tiplerini kullanır; `Role`, `Permission` ve matris ortak dildir.
4. **Scorecard** modülü hiçbir komut çağırmaz ve hiçbir veri yazmaz.
5. **PublicQuote** yalnız Quotes'un iki public kontratını (teklifi görüntüleme, onaylama) kullanır; iç
   API'nin JWT kimlik doğrulama şemasına ve Api projesine referans vermez.
6. Tenant filtresini atlatan sorgular (`IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw`, ham SQL) yalnız
   Tenancy & Identity modülünde bulunur. Her iş varlığı `tenant_id` taşır (bir test, `ITenantOwned`
   olmayan iş varlığı bulunmadığını doğrular).
   - *Spec 0003 ile etkin* (`TenantIsolationTests`): `IgnoreQueryFilters`, `FromSql*`, `ExecuteSql*`,
     `SqlQuery*`, `ExecuteUpdate*`, `ExecuteDelete*` ve `TenantSystemScope.Begin` çağrısı yalnız
     `Scorecard.Infrastructure.Identity`'de. Ham ADO.NET (`Npgsql` namespace'indeki tipler, istisna tipleri
     hariç; `System.Data.Common` `DbConnection`/`DbCommand`/`DbBatch`; `GetDbConnection`) yalnız Identity,
     `Scorecard.Infrastructure.Health` ve `DependencyInjection`'da. EF modelindeki her varlık `ITenantOwned`
     ya da açık izin listesindedir (`Organization`, `Session`, `RefreshTokenRow`, `EventLogRow`).
   - *Spec 0008 ve 0011:* `OrganizationOpening` ve `OwnerPasswordReset`'i yalnız `OperatorCommand` kullanır (mimari test); uç bağlanamaz.

## Deliberately out of scope
v1'de yok: muhasebe entegrasyonu (Paraşüt/Logo, v2), çoklu para birimi (v3), teklif PDF üretimi (v2),
aktivite/görev takibi, dış API (v2), SSO (v2), bildirimler (v2), tahakkuk esası (v3), projeksiyon/senaryo
analizi (v3), sektör şablonları (v3), on-prem kurulum, mikroservis, mesaj kuyruğu, ay kilidi.
Mobilde yalnız karne ekranı responsive'dir; veri giriş ekranları masaüstü içindir.
