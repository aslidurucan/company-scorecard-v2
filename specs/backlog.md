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
- **B-12** — Giriş güvenlik olayları (`LoginFailed`, `AccountLocked`, `IpRateLimited`) isteğin `cancellationToken`'ı ile yazılıyor; istemci bağlantıyı keserse Redis sayacı artar ama olay kaydı düşebilir (kod okumasından, yeniden üretilmedi) — Source: spec 0003, review round 2 (src/backend/Scorecard.Application/Identity/Login.cs:55, 69, 81, 85, 113) — Severity: Low
  — Recommendation: olaylar istekten bağımsız, zaman aşımlı bir token'la yazılsın ve iptal testi eklensin; başarılı girişin oturum açma işlemi isteğe bağlı kalabilir — Deferred by: aslidurucan, 2026-12-25, spec 0002 kodunda, spec 0003'ün kriterlerini ve kilit korumasını etkilemiyor
- **B-13** — `GET /api/customers?q` arama metni adres satırında gider; nginx erişim kaydı müşteri unvanını tutabilir — Source: spec 0004, plan check round 1 (I-2) — Severity: Low
  — Recommendation: nginx erişim kaydı biçiminden sorgu metni çıkarılsın (`$uri`), üretim dağıtımını getiren spec'te doğrulansın — Deferred by: aslidurucan, 2026-12-26, bugün yalnız geliştirme ortamı var
- **B-14** — Teklif kaydında sunucu kaydeder ama yanıt kaybolursa kullanıcı yeniden dener ve ikinci bir taslak açılabilir; bu sürümde taslak silinemez — Source: spec 0004, plan Risks 6 — Severity: Low
  — Recommendation: pilotta görülürse `POST /api/quotes` bir istek anahtarı (idempotency key) alsın — Deferred by: aslidurucan, 2026-12-26 (plan 0004 onayı), çift tıklama zaten tek teklif açar (AC-1)
  — Ek (review round 2, L-6): kayıt sürerken "← Teklif Hattı", menü ya da tarayıcının geri düğmesiyle çıkan kullanıcı sonucu görmez ve ikinci bir taslak açabilir. Recommendation: istek anahtarına ek olarak, ekrandan ayrıldıktan sonra tamamlanan başarılı kayıt da listeyi tazelesin — Deferred by: aslidurucan, 2026-12-26
- **B-15** — Telefonda ilgili öğe ekranın dışında kalabiliyor: taslak kaydedilince odaklanan teklif başlığı (liste ayrıntıdan sonra gelirse) ve düğme ekranın altındayken çıkan çakışma uyarısı — Source: spec 0004, VERIFY round 2 (L-3, L-4) — Severity: Low
  — Recommendation: başlık, liste geldikten sonra; uyarı, çıkınca görünür alana kaydırılsın (`QuoteDetail.tsx`) — Deferred by: aslidurucan, 2026-12-26, veri kaybı yok, hiçbir kabul kriteri bozulmuyor
- **B-16** — Spec 0006'dan ayrılan dilim: tahsilat ve kısmi tahsilat, GECİKTİ görünümü, işi tamamlama ve iptal, plan düzenleme, teklifsiz iş. O zamana kadar yanlışlıkla kazanılan teklifin işi iptal edilemez, dönemi geçen satır BEKLİYOR görünür — Source: spec 0006, Constraints (Split) — Severity: Medium
  — Recommendation: sıradaki spec "Tahsilat ve iş yönetimi" olsun (BR-7, BR-8, BR-11, BR-12) — Deferred by: aslidurucan, 2026-12-27, spec 0006 onayında ayrıldı
- **B-17** — Sayfadaki geri bağlantısıyla ("← Teklif Hattı" gibi) çıkınca klavye odağı yeni sayfaya taşınmıyor; aynı desen kazanma, teklif formu, iş ayrıntısı ve kullanıcı ayrıntısı sayfalarında var — Source: spec 0006, review round 2 (L-2; src/frontend/src/quotes/WinQuotePage.tsx:240, QuoteFormPage.tsx:170, JobDetailPage.tsx:90, UserDetailPage.tsx:19) — Severity: Low. Aynı kapsamda: kazanma sayfası yüklenirken 403 gelirse başlıktaki odak kayboluyor (review round 3, L-1; WinQuotePage.tsx:219-224 yalnız form göründükten sonrasını kapsar)
  — Recommendation: tek sayfaya yama yerine, sayfa geçişlerinde odak uygulama genelinde ele alınsın — Deferred by: aslidurucan, 2026-12-27, 0006'dan önce de var olan genel gezinme davranışı; formun kendi açma ve kapama düğmeleri düzeltildi; round 3 L-1 de aynı gün ertelendi: yalnız rol yükleme sırasında değişirse olur
- **B-18** — Kayıp ya da vazgeçme kaydında 403 gelince ayrıntı "Teklif yüklenemedi" ve bağlantı sorunu yazıyor; neden yetki. Aynı kapsamda, denenmedi: teklif ve revizyon formlarında Kaydet düğmesi istek sürerken kapandığı için 503 ve 409 sonrasında klavye odağı kaybolabilir (`RevisionForm.tsx:58`, `QuoteFormPage.tsx:102`). Teklif Hattı'nda aynı odak kaybı: listede "Daha fazla göster" ve hata kutusundaki "Tekrar dene" (`QuotesPage.tsx`), ayrıntıda "Gönderildi olarak işaretle" 503 ya da 400 dönünce (`QuoteDetail.tsx:199-209`), kayıt başarılı olup ya da "Sonuçlananları göster" deyip liste 503 dönünce açılan hata kutusu (VERIFY round 2, L-1; hata kutusunun başlığı odağı alsın) — Source: spec 0006, VERIFY round 1 (L-1c, M-1) ve review round 4 (L-1; src/frontend/src/quotes/QuoteDetail.tsx:67) — Severity: Low
  — Recommendation: ayrıntı paneli 403 için kendi metnini göstersin; 0004 formlarının odağı gerçek tarayıcıda denensin, 0006'daki çözüm uygulansın — Deferred by: aslidurucan, 2026-12-27, nadir durum ve spec 0004'ten gelen desen
- **B-19** — Token maliyeti karşılaştırması: 0007'den sonraki ilk benzer spec'in (beklenen: B-16) ship'inde ağırlıklı maliyet ve kalite ölçüleri `docs/token-cost.md` referansıyla (0006) karşılaştırılır. Hedef en az %40 düşüş; düzeltme turu, gerileme ve kaçan hata artmaz — Source: spec 0007, Requirement 8 — Severity: Info
  — Recommendation: `./scripts/tokens NNNN` ship'te koşulsun, sonuç kalem kalem (yazma, okuma, çıktı; ana oturum, alt ajan) yazılsın. Hedef tutmazsa ya da bir kalite ölçüsü kötüleşirse nedeni ve öneri insana sunulsun; ilk bakılacak yer alt ajanların payı — Deferred by: aslidurucan, 2026-12-27 (spec 0007 onayı), ancak o spec bitince ölçülebilir
- **B-20** — Süreç araçlarının kalan üç küçük eksiği — Source: spec 0007, VERIFY round 1, I-3, I-4, I-5 — Severity: Info
  — Recommendation: (1) `process-rules.test.mjs`: `gate triage NNNN --verify` sonrasında status'un SHIP dediği sınansın. (2) `token-report.test.mjs`: içeriği `null` olan kayıt satırıyla beklenmeyen hata iletisinin içerik taşımadığı sınansın. (3) `docs/token-cost.md`, Bilinen sınırlar: seyrek komut biçimlerinde işaretin kaçabileceği de yazılsın — Deferred by: aslidurucan, 2026-12-27, davranış bugün doğru, yalnız test ve belge eksik
