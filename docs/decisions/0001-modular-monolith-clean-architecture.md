# ADR 0001 — Modüler monolit, Clean Architecture ve CQRS; tek veritabanında satır bazlı tenant izolasyonu

- Status: Accepted
- Date: 2026-12-20

## Context
Şirket Karnesi, 5–100 kişilik KOBİ'ler için çok kiracılı bir SaaS'tır. v1'in performans hedefi kurum
başına en çok 10 kullanıcı ve yılda 2.000 teklif, karnenin de 2 saniyenin altında açılmasıdır. Brief
(§7–8) .NET, Clean Architecture, CQRS, PostgreSQL ve Redis'i öngörüyor. Ekip küçük; ürün bir kursun vaka
ürünü olarak mimari dersleri (izolasyon, katmanlar, önbellek geçersiz kılma) gerçek senaryoda göstermeli.
Kiracılar arası veri sızıntısı ürünün en pahalı hatasıdır.

## Decision
Backend'i tek dağıtılabilir bir modüler monolit olarak, Clean Architecture katmanları ve Application'da
CQRS ile kuruyoruz (`docs/architecture.md`). Kiracılar tek bir PostgreSQL veritabanında, her iş tablosundaki
`tenant_id` ve EF Core global sorgu filtresiyle ayrılıyor. CQRS dağıtıcısı olarak MIT lisanslı, kaynak
üreteci kullanan `Mediator` paketi seçildi.

## Consequences
- Kazanç: tek dağıtım, tek işlem sınırı. Zincir geçişleri aynı veritabanı işleminde tutarlı kalıyor.
  Mimari testler modül sınırlarını zorluyor; bir modül ileride ayrılabilir.
- Kazanç: tek veritabanında işletim ucuz; migration tek yerde.
- Bedel: izolasyon uygulamanın doğruluğuna bağlı. Bir filtre atlatması bütün kiracıları etkiler. Bu yüzden
  izolasyon hassas alandır, komşu kiracı regresyon paketi her check'te koşar ve filtreyi atlatan API'ler
  tek modülle sınırlıdır.
- Bedel: modüller tek süreçte ölçeklenir; gürültülü bir kiracı diğerlerini etkileyebilir (rate limiting ile
  hafifletilir).

## Alternatives considered
- **Mikroservisler:** hedef yük için gereksiz dağıtık sistem maliyeti (ağ, tutarlılık, işletim); zincir
  geçişleri dağıtık işlem gerektirirdi.
- **Kiracı başına şema ya da veritabanı:** daha güçlü izolasyon, ama 5–100 kişilik müşteri segmentinde
  migration ve işletim maliyeti orantısız. Satır bazlı izolasyon testlerle korunabiliyor.
- **MediatR:** 2025'te ticari lisansa geçti; aynı işi lisans riski olmadan yapan bir alternatif var.

## Revisit triggers
- Bir kiracının yükü diğerlerinin p95 hedefini bozarsa.
- Kurumsal paket (v2) fiziksel veri ayrımı ya da veri yerleşimi şartı getirirse.
- Bir modülün bağımsız ölçeklenme veya dağıtım ihtiyacı doğarsa.
