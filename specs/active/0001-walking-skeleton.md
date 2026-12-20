# Spec 0001 — Walking skeleton: araç zinciri ve boş Karne ekranı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Self-critique: done

## Intent
Ekip, ürünün ilk uçtan uca dilimini istiyor: sunucudan veri alan, boş durumdaki bir Karne ekranı.
Bu dilim üç şeyi kanıtlar: araç zinciri gerçekten çalışıyor (Docker'da .NET 10, React 19, PostgreSQL 18,
Redis 8, k6); önyüzden veritabanına kadar bütün katmanlar birbirine bağlı; `scripts/check.conf`'taki
adımlar her iki profilde gerçek testler koşturuyor ve arkalarında süreç bırakmıyor. Başarının ölçüsü:
bu makinede ve CI'da yeşil `./scripts/check` (fast + full), temiz residue ve brief Ekran 1 düzenindeki boş
Karne. Bu dilimde giriş ve kiracı bağlamı (spec 0002'de), iş verisi ve gerçek karne hesabı yok.

## Requirements
1. Uygulama (önyüz, API, PostgreSQL, Redis) yerelde tek bir komutla ayağa kalkar ve tek komutla iner;
   geliştirici makinesinde Docker dışında araç gerektirmez.
2. Sistem, kendisinin ve veritabanının erişilebilir olup olmadığını bildiren bir sağlık kontrolü sunar.
3. Karne ekranı açılış ekranıdır. Gösterdiği değerleri sunucudan alır; sunucu henüz hiçbir veri
   olmadığını bildirir ve ekran bunu boş durum olarak gösterir. Ekranda sabit kodlanmış rakam yoktur.
4. Ekran yerleşimi brief Ekran 1'in bilgi mimarisini korur: kenar menü, üst çubuk, dört kahraman kart,
   6 aylık hedef/gerçekleşme alanı, geciken tahsilatlar ve gider dağılımı panelleri.
5. Henüz yapılmamış menü öğeleri "Yakında" olarak görünür ve bir yere götürmez.
6. Doğrulama sözleşmesi (`./scripts/check`) bu dilimle etkinleşir: fast ve full profillerin her test
   katmanında (backend birim, mimari, önyüz bileşen, entegrasyon, yük) en az bir gerçek test koşar.

## User experience
- **Flow:** kullanıcı uygulamanın adresini açar → Karne ekranı yüklenir (yükleniyor durumu) → boş
  durum görünür. Veri alınamazsa hata durumu görünür; "Tekrar dene" yeniden ister.
- **States:**
  - *yükleniyor:* kahraman kartlarda ve grafik alanında iskelet göstergeleri;
  - *boş (success, veri yok):* dört kart "—" ve kendi açıklaması ("Henüz hedef girilmedi",
    "Henüz teklif yok", "Henüz tahsilat veya gider yok", "Geciken tahsilat yok"); grafik alanında
    "Henüz gösterilecek veri yok"; paneller "Geciken tahsilat yok." ve "Bu ay henüz gider girilmedi.";
  - *hata:* "Karne yüklenemedi" mesajı ve "Tekrar dene" düğmesi; kartlar gösterilmez;
  - *yetki yok:* bu dilimde yok; giriş ve roller spec 0002'de.
- **Design reference:** Claude artifact "Şirket Karnesi — Giriş ve boş Karne mockup (spec 0001/0002)",
  https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1797758541-3105` (2026-12-20).
  Bu spec için artboard'lar: "Karne — boş durum (masaüstü)" (Tweaks › state: boş / yükleniyor / hata) ve
  "Karne — boş durum (telefon)". Üst çubuktaki kullanıcı adı, rol ve "Çıkış" spec 0002'ye aittir; bu
  dilimde üst çubuk yalnız dönem başlığını gösterir.
- **Accessibility:** tüm etkileşimli öğelere klavyeyle ulaşılır, odak görünür; menü `nav` olarak
  işaretlidir, seçili öğe belirtilir; hata mesajı ekran okuyucuya duyurulur; metin kontrastı en az 4.5:1;
  dokunma hedefleri en az 44 px.

## Constraints & out of scope
- Sensitive area: none — Bu dilim kiracı verisine, kimliğe, public bağlantıya, içe aktarıma ya da para
  hesabına dokunmuyor. Karne yalnız "veri yok" bilgisini taşıyor, hesap yapmıyor.
- Split: bootstrap sonrası clarify'da önerildi ve kabul edildi (2026-12-20). Bu spec 0001'dir; giriş,
  kiracı bağlamı, roller ve oturum spec 0002'dedir.
- Kapsam dışı: giriş/çıkış, kullanıcı ve kurum kayıtları, RBAC, karne hesapları, Redis önbelleği
  kullanımı (Redis yalnız ayağa kalkar ve sağlık kontrolünde görünür), OpenTelemetry/Grafana panoları,
  diğer beş ekran.
- k6 bu dilimde yalnız sağlık kontrolü ve karne isteği için bir duman senaryosu koşar; ay sonu senaryosu ve
  429 davranışı ilgili spec'lerde gelir.
- Araç zinciri yalnız Docker imajlarıdır (`docs/conventions.md`); CI'da tam profil koşar.
- Desteklenen tarayıcılar: Chrome, Edge, Firefox ve Safari'nin güncel iki sürümü.
- Dönem başlığı takvim çeyreğidir; mali yıl başlangıcı kurum ayarlarıyla birlikte gelir.
- Mimari testler bu dilimde yalnız Forbidden dependencies 1–2'yi kapsar; 3–6, ilgili modülü getiren spec'te eklenir.

## Acceptance criteria
- [ ] AC-1 — Tek komut uygulamayı (önyüz, API, PostgreSQL 18, Redis 8) ayağa kaldırır, tek komut indirir; Docker dışında yerel araç gerekmez.
- [ ] AC-2 — Sağlık kontrolü, API, PostgreSQL ve Redis erişilebilirken "sağlıklı"; PostgreSQL ya da Redis erişilemezken "sağlıksız" bildirir.
- [ ] AC-3 — Karne ekranı açılışta kenar menüyü (Karne seçili; Teklif Hattı, İşler ve Gelir, Giderler, Hedefler, Ayarlar "Yakında" ve bir yere götürmez), dönem başlığını (sunucu saatine göre Europe/Istanbul'da içinde bulunulan takvim çeyreği, ör. "Karne — 2026 Q4") ve "Tüm tutarlar KDV hariç" notunu gösterir.
- [ ] AC-4 — Sunucu veri olmadığını bildirdiğinde ekran boş durumu gösterir: dört kart "—" ve User experience'taki açıklamalar, grafik alanı ve iki panel kendi boş mesajlarıyla.
- [ ] AC-5 — Sunucu yanıtı beklenirken yükleniyor durumu (iskelet göstergeleri) görünür.
- [ ] AC-6 — Sunucu 10 saniye içinde yanıt vermezse ya da hata dönerse "Karne yüklenemedi" ve "Tekrar dene" görünür; "Tekrar dene" başarılı yanıt alırsa boş durum görünür.
- [ ] AC-7 — Telefon genişliğinde (≤ 480 px) menü üst çubuğa iner, kartlar ve paneller alt alta dizilir, yatay kaydırma olmaz.
- [ ] AC-8 — Klavye yolu: Tab ile tüm etkileşimli öğelere ulaşılır, odak görünür; hata mesajı `role="alert"` ile duyurulur.
- [ ] AC-9 — `./scripts/check --fast` ve `./scripts/check` bu makinede ve CI'da yeşildir; her profilde her test adımı sıfırdan fazla test koşturur; `Residue: clean (fast + full)`.
- [ ] AC-10 — Mimari testler `docs/architecture.md` Forbidden dependencies 1 ve 2'yi doğrular; bilinçli bir ihlal (Domain'den EF Core referansı) check'i kırmızıya düşürür.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
