# Backlog — deferred findings

Findings triaged as **defer**: real, but fixed later by decision (`workflows/feature-development.md`,
step 7) — a human's, or `auto` by the Approvals rule (a Low/Info finding still reported after
fix-2 lands here with `Deferred by: auto`). Nothing lands here without that decision; noise is rejected in the triage record, not parked here.

- A criterion moved out at the ship gate (R-08, `→ moved to B-<n>`) lands here too, by the
  human's ship decision; the entry names the spec and criterion.
- One entry per finding, newest last. Delete the entry in the commit of the work that closes it.
- An entry that grows into new behavior becomes a spec (`specs/active/`), not a fix.

<!-- Format (labels stay English):
- **B-<n>** — <finding, one line> — Source: spec <NNNN>, review round <n> (<file:line>) — Severity: <…>
  — Recommendation: <the reviewer's action> — Deferred by: <name, or auto>, <YYYY-MM-DD>, <why>
  A decision deferred at bootstrap (its REPORT) uses Source: bootstrap <YYYY-MM-DD>.
-->

- **B-1** — Fiyatlama modeli: kurum başına sabit mi, kullanıcı başına mı? (brief §12) — Source: bootstrap 2026-12-20 — Severity: Info
  — Recommendation: kurum başına sabit, düşük giriş fiyatlı bir paket (segment Excel'den geliyor; kullanıcı başı fiyat ekip içi paylaşımı caydırır); satış kararı — Deferred by: bootstrap röportajı, 2026-12-20, iş kararı, ilk özelliği engellemiyor
- **B-2** — Public onayın hukuki değeri: e-imza değil, sipariş teyidi olarak sözleşme şartlarına bağlanmalı (brief §12) — Source: bootstrap 2026-12-20 — Severity: Medium
  — Recommendation: public onay spec'inden önce hukuk görüşü alınsın; onay ekranına sipariş teyidi metni ve şartlara bağlantı eklensin — Deferred by: bootstrap röportajı, 2026-12-20, hukuk + satış kararı
- **B-3** — Rate limit eşikleri ve public token ömrü (varsayılan 21 gün) pilotla kalibre edilecek (brief §12) — Source: bootstrap 2026-12-20 — Severity: Low
  — Recommendation: konfigürasyonda başlangıç değerleri (public uç: IP başına 30 istek/dk, token başına 10 istek/dk; giriş: 5 hatalı denemede 15 dk kilit), pilot sonrası güncelle — Deferred by: bootstrap röportajı, 2026-12-20, veri gerektiriyor
- **B-4** — KVKK: EventLog'daki IP adresi ve müşteri iletişim verisinin saklama süresi ve silme talebi akışı — Source: bootstrap 2026-12-20 — Severity: Medium
  — Recommendation: IP için 12 ay saklama ve ardından anonimleştirme; pilot öncesi bir spec ile karara bağlansın — Deferred by: bootstrap (agent tespiti, insan kararı bekliyor), 2026-12-20, ilk özelliği engellemiyor
- ~~**B-5**~~ — **Kapandı:** spec 0002 (AC-6, `FallbackPolicy`; `ScorecardEndpointTests.GetScorecard_NoSession_Returns401`), 2026-12-20. `/api/scorecard` spec 0001'de kimliksiz açık; docs/security.md varsayılan ret kuralının geçici istisnası — Source: spec 0001, plan check round 2 (specs/plans/0001-plan.md, Risks) — Severity: Info
  — Recommendation: spec 0002'nin bir kabul kriteri bu ucu kimlik zorunlu yapsın (başka kiracı/kimliksiz → 401/404) — Deferred by: auto, 2026-12-20, 0002 ANALYZE'ında kapanır
- **B-6** — ANEW `scripts/selftest` pre-push senaryoları gerçek `scripts/check.conf`'u uygulama kodu olmayan fikstürde koşuyordu; adımlar etkinleşince CI `doctor` işi kırmızı. Yerel yama: `stub_selftest` fikstürde check.conf'u no-op yapar (plan 0001, A-4) — Source: spec 0001 BUILD, CI koşusu 50612202341 — Severity: Low
  — Recommendation: ANEW upstream'e bildirilsin; `/upgrade` sırasında yama korunmalı ya da upstream düzeltmesiyle değiştirilmeli — Deferred by: aslidurucan, 2026-12-20, upstream kararı
- **B-7** — nginx: HSTS yok (docs/security.md:20) ve güvenlik başlıkları üç konumda kopya; /api ve /health sunucu düzeyi başlıkları devralıp API'nin nosniff/Referrer-Policy başlıklarını yineliyor — Source: spec 0001 review round 1 (L-2, I-1) — Severity: Low
  — Recommendation: TLS sonlandırmayı getiren spec'te HSTS eklensin; başlıklar tek `include` snippet'ine alınıp yalnız HTML/asset konumlarında kullanılsın, API konumlarında `proxy_hide_header` ya da başlıksız — Deferred by: auto, 2026-12-20, bu dilimde TLS yok, işlevsel etki yok
- **B-8** — Gider paneli ay etiketi istemci saatinden (`new Date()`), dönem başlığı sunucu `TimeProvider`'ından; sınırda ya da yanlış ayarlı istemci saatinde uyumsuzluk — Source: spec 0001 review round 1 (L-3) — Severity: Low
  — Recommendation: gider verisini getiren spec'te ay (`month`) DTO'da dönemle birlikte sunucudan gelsin — Deferred by: auto, 2026-12-20, AC'yi etkilemiyor, API sözleşmesi değişikliği
- **B-9** — `scripts/dk` konteynerleri root koşuyor; Linux host'ta bind mount'taki bin/obj/TestResults root sahipli kalır — Source: spec 0001 review round 1 (L-4) — Severity: Low
  — Recommendation: Linux dalında `--user "$(id -u):$(id -g)" -e HOME=/tmp/home` ve uygun önbellek yolları — Deferred by: auto, 2026-12-20, bugünkü makine Windows, CI runner geçici
- **B-10** — event_log salt-ekleme kuralı trigger'larla korunuyor; uygulamanın DB rolü hâlâ tablo sahibi ve trigger'ı kaldırabilir — Source: spec 0002 plan check — Severity: Low
  — Recommendation: migration'ları ayrı bir sahip rolüyle koşup uygulama rolünden event_log üzerinde `UPDATE`/`DELETE`/`TRUNCATE` (ve trigger değiştirme) yetkisi alınsın; üretim dağıtımını getiren spec'te — Deferred by: plan 0002, 2026-12-20, tek rol geliştirme düzeni
- **B-11** — `Ports.cs:26` özet satırı (`Brute-force state…`) `ILoginThrottle` yerine araya giren `ReservationStatus` enum'unu belgeliyor; arayüzün özeti yok — Source: spec 0002 review round 3 (I-1) — Severity: Info
  — Recommendation: özet `ILoginThrottle`'ın üstüne taşınsın, `ReservationStatus` ve `AttemptReservation`'a birer satırlık özet yazılsın; Ports.cs'e bir sonraki dokunuşta (spec 0003) — Deferred by: aslidurucan, 2026-12-20, davranış etkisi yok
