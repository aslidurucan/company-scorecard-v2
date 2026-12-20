# ADR 0002 — Npgsql ailesinin PostgreSQL License'ı kabul edilir

- Status: Accepted (aslidurucan, 2026-12-20)
- Date: 2026-12-20

## Context
`docs/security.md` (Dependencies) yalnız MIT, Apache-2.0, BSD ve ISC lisanslarına izin veriyor; başka bir
lisans ADR istiyor. `Npgsql` (spec 0001'den beri kullanımda) ve spec 0002 ile gelen
`Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, NuGet nuspec'inde `PostgreSQL` lisansını taşıyor.
Plan 0001 bu paketi "MIT veya Apache-2.0" diye kaydetmişti; bu kayıt yanlıştı (R-10, plan 0002 plan check
round 1 I-2). .NET'ten PostgreSQL'e bağlanmanın fiilî tek bakımı yapılan sürücüsü Npgsql'dir ve EF Core
sağlayıcısı da aynı projeden gelir.

## Decision
Npgsql ailesinin PostgreSQL License'ını kabul ediyoruz ve lisansı `docs/security.md` izin listesine
ekliyoruz. Lisans OSI onaylıdır; içeriği MIT/BSD gibi izin vericidir (telif ve feragat notunun korunması
dışında yükümlülük yoktur).

## Consequences
- Kazanç: PostgreSQL'e resmî, bakımı yapılan sürücü ve EF Core sağlayıcısıyla bağlanıyoruz; ek risk yok.
- Kazanç: plan 0001'deki yanlış lisans kaydı açıkça düzeltiliyor (shipped spec değişmeden).
- Bedel: izin listesi bir lisans büyüyor; yeni gelen her PostgreSQL License'lı paket yine planda adı ve
  sürümüyle geçmek zorunda.

## Alternatives considered
- **Başka bir sürücü:** bakımı yapılan, izin listesindeki bir lisansla eşdeğer bir .NET PostgreSQL sürücüsü yok.
- **EF Core yerine ham Npgsql:** lisans sorununu çözmez (Npgsql de aynı lisansta) ve `docs/security.md`
  "yalnız EF Core / parametreli sorgu" kuralının yararını azaltır.

## Revisit triggers
- Npgsql'in lisansı değişirse.
- Kurumsal bir lisans politikası izin listesini daraltırsa.
