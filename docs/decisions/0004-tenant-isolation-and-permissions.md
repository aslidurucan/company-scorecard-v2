# ADR 0004 — Kurum sınırı EF global filtresiyle, rol yetkileri koddaki izin matrisiyle

- Status: Accepted (aslidurucan, 2026-12-25)
- Date: 2026-12-21

## Context
Spec 0003, bir kurumun kullanıcılarının yalnız kendi kurumunun verisini görmesini ve her rolün yalnız
yetki matrisinin izin verdiği işi yapmasını istiyor. Kural ekranlara tek tek bırakılmamalı: sonra gelecek
Teklif, İş, Gider ve Hedef işlevleri korumayı kendiliğinden almalı ve atlayamamalı (Req 1, 3). Başka kurumun
kaydı "bulunamadı" gibi görünmeli; işlev düzeyindeki ret ise geneldir (Req 2, 4). Her ret ve tek kayıtlık
"bulunamadı" olay kaydına düşer (Req 5). Rol, sunucunun doğruladığı oturumdan gelir (ADR-0003).

## Decision
- **Okuma sınırı:** `ITenantOwned` her varlığa EF Core global sorgu filtresi
  `OrganizationId == CurrentOrganizationId` uygulanır. Değer her sorguda `ITenantContext`'ten okunur;
  bağlam yoksa sorgu `TenantContextMissingException` ile durur (fail closed). Filtrenin çalışma zamanı
  anahtarı yoktur. Kurumlar arası okuma (girişteki e-posta, tazelemedeki kullanıcı) yalnız Tenancy &amp;
  Identity modülünde `IgnoreQueryFilters()` ile yapılır.
- **Yazma sınırı:** `OrganizationId` her `ITenantOwned` varlıkta concurrency token'dır; başka kurumun
  satırına denk gelen taslak `UPDATE`/`DELETE` 0 satır etkiler ve hata verir. `SaveChanges` koruması
  eklenen, değişen ya da silinen her `ITenantOwned` kaydın kurumunu bağlamla karşılaştırır ve kurum
  değiştirmeyi reddeder. Bağlamsız yazma yalnız istek kapsamlı (scoped) bir sistem kapsamı açıkken
  serbesttir; sistem kapsamı yalnız yazmayı gevşetir, filtreyi açmaz ve yalnız Identity'de açılır.
- **Atlama kanalları mimari testle kapalıdır:** `IgnoreQueryFilters`, `FromSql*`, `ExecuteSql*`,
  `SqlQuery*`, `ExecuteUpdate*`, `ExecuteDelete*` ve sistem kapsamı yalnız Identity'de; ham ADO.NET
  (`Npgsql`, `System.Data.Common`) yalnız Identity, Health ve DI kaydında. EF modelindeki her varlık ya
  `ITenantOwned`'dır ya da açık izin listesindedir.
- **Rol yetkileri:** izinler koddaki tek bir matristen (`RolePermissions`) türer. Her Mediator isteği
  tam olarak bir erişim özniteliği taşır (`[RequiresPermission]` ya da `[AnonymousRequest]`); bir
  pipeline davranışı özniteliksiz isteği reddeder ve izni olmayan rolü handler çalışmadan 403 ile durdurur.
  İzinler oturum profiliyle istemciye gider; istemci yalnız menüyü süzer, karar sunucudadır.
- **Yanıtlar ve kayıt:** işlev düzeyinde ret 403 `urn:scorecard:authz:forbidden`; başka kurumun, var
  olmayan ve biçimi bozuk kaydı aynı 404 `urn:scorecard:not-found` (gövde ve başlıklar eşit, `traceId`
  yok). İkisi de `AccessDenied` / `RecordNotFound` olarak, ayrı bir iş biriminde olay kaydına yazılır;
  kayıt yazılamazsa 503. İkisi `Result<T>` yerine istisnayla (`ForbiddenException`, `NotFoundException`)
  taşınır: ret, handler çalışmadan ve her yanıt tipinde aynı biçimde pipeline'dan çıkmalı; yanıt ve kayıt tek
  bir yerde (`AccessProblemHandler`) üretilmelidir.

## Consequences
- Yeni bir iş varlığı `ITenantOwned` olduğu anda okuma ve yazma sınırını alır; unutulursa mimari test
  kırmızıya düşer. Yeni bir istek türü erişim özniteliği olmadan derlenir ama ilk çağrıda reddedilir ve
  birim testi kırmızıya düşer.
- Filtre değeri her sorguda bir parametre olarak okunur; EF'in sorgu önbelleği korunur.
- Rol değişikliği en geç bir sonraki tazelemede (≤ 15 dk) etkili olur; anında etki isteyen işlev oturumu
  kapatmalıdır (spec 0003, Req 8).
- Her ret ve "bulunamadı" ayrı bir bağlantıyla yazılır; kurum başına ≤ 10 kullanıcıda önemsiz.
- Kurumlar arası her okuma Identity'de yoğunlaşır: bu modülün değişiklikleri hassas alan incelemesi ister.
- Veritabanı düzeyinde ikinci bir savunma (PostgreSQL RLS) yoktur; uygulama katmanı tek savunmadır.

## Alternatives considered
- **PostgreSQL row-level security:** veritabanında ikinci savunma sağlar, ama oturum başına
  `SET app.organization_id` ve bağlantı havuzu ile kapsam yönetimi ister; veritabanı rolleri henüz
  ayrılmadı (B-10). Bugün maliyeti yüksek; B-10 ile yeniden değerlendirilir.
- **Her sorguya elle `Where(OrganizationId == …)`:** atlanabilir; spec'in "otomatik, atlanamaz" şartını
  karşılamaz.
- **Repository tabanlı filtre:** filtre bir sınıfta toplanır ama `DbContext`'e doğrudan erişen kod onu
  atlar; mimari kuralla korunması EF filtresinden zordur.
- **ASP.NET Core yetki politikaları uç başına:** uç düzeyinde iyi çalışır ama Mediator isteğinin kendisi
  korunmaz; aynı istek başka bir uçtan ya da arka plan işinden çağrılırsa kontrol atlanır.

## Revisit triggers
- B-10 (veritabanı rolleri) ele alındığında: RLS ikinci savunma olarak.
- Arka plan işi ya da kurumlar arası rapor ihtiyacı doğduğunda: sistem kapsamı ve filtre modeli.
- Bir sorguda filtre parametresinin okunmadığı (EF davranış değişikliği) görülürse: interceptor.
