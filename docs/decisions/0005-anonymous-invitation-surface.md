# ADR 0005 — Davet, oturumsuz ikinci yüzeydir; yalnız bekleyen davet saklanır; kurumu işletmeci komutu açar

- Status: Accepted (aslidurucan, 2026-12-31)
- Date: 2026-12-30
- Extended by: `0007-password-reset-surface.md` (üçüncü oturumsuz yüzey, 2027-01-02)

## Context
Spec 0008 ile gerçek bir şirket ürünü kullanmaya başlar: ürünün işletmecisi kurumu açar, Sahip ekibini davet eder,
davet edilen kişi giriş yapmadan parolasını belirler. Bu üç işin ortak sorunu, oturum ve kurum bağlamı olmadan
kurumlara ait veri yazmaktır (ADR-0004 bunu bilerek kapatır). Bağlantı sızabilir, eskiyebilir ve aynı anda iki kez
kullanılabilir. Geçersiz bağlantının neden geçersiz olduğu da bir bilgidir ve sızmamalıdır (Req 3).

## Decision
- **Oturumsuz yüzey iki istekle sınırlıdır:** `PreviewInvitationQuery` ve `AcceptInvitationCommand`. Kişiyi bağlantının
  kendisi doğrular: 256 bit rastgele değer, veritabanında yalnız SHA-256 özeti. Bağlantı istek gövdesinde gider;
  tarayıcı adresinde `#` işaretinden sonra durur, sunucuya ve erişim kayıtlarına hiç ulaşmaz. İki istek IP başına
  ortak bir sayaçla sınırlanır.
- **Tabloda yalnız bekleyen davet durur.** Kabul ve iptal satırı siler, yenileme özeti değiştirir; iz olay kaydındadır.
  Kullanılmış, iptal edilmiş, yenilenmiş ve hiç var olmamış bağlantı aynı "bulunamadı" sonucuna düşer; süresi dolmuş
  olan da aynı yanıtı alır. Özet aynı zamanda satırın sürümüdür (concurrency token): yarışan iki işlemden biri kazanır.
- **Kurumu, sunucuda çalışan işletmeci komutu açar** (`Scorecard.Api open-organization`, `renew-first-invitation`).
  Hiçbir uç bu işi çağırmaz (mimari test). Komut web sunucusunu açmaz, kendi servis kümesini kurar ve kurum bağlamı
  taşımaz (`NoTenantContext`).
- **Bağlamsız yazma yalnız `InvitationStore`'dadır:** kabul, kurum açma ve ilk davetin yenilenmesi `TenantSystemScope`
  içinde kaydedilir. ADR-0004'ün filtresi ve yazma koruması diğer her yerde aynen geçerlidir.

## Consequences
- Geçersiz bağlantının nedeni hiçbir yanıttan anlaşılmaz; kişisel veri gereğinden uzun durmaz.
- İptal edilen ya da kabul edilen davet listelenemez; yalnız olay kaydından izlenir.
- İnternete açık ikinci bir yüzey vardır ve her değişikliği hassas alan incelemesi ister.
- Kaybolan bağlantı geri getirilemez, yalnız yenilenir.
- İşletmecinin sunucuya erişimi gerekir; kurum açma bir ekran değildir ve komut geçmişinde ad ile e-posta kalabilir.
- Sistem kapsamının artık geliştirme verisi dışında da bir kullanıcısı vardır.

## Alternatives considered
- **Davete durum sütunu (bekliyor, kullanıldı, iptal):** geçmiş ekranda görünürdü, ama her yanıtın durumu
  gizlemesi ayrıca korunmalı ve kişisel veri silinmeden dururdu.
- **İmzalı, durumsuz bağlantı (JWT):** tablo gerektirmezdi; tek kullanım ve anında iptal için yine kayıt tutulurdu.
- **Kurum açan yönetim ucu ya da ekranı:** işletmeci için ayrı bir kimlik ve yetki düzeni ister; pilotta birkaç
  kurum için fazla ve internete açık yeni bir hedef olurdu.
- **Bağlantı adres yolunda (`/davet/<bağlantı>`):** nginx erişim kaydına düz metin düşerdi.

## Revisit triggers
- E-posta gönderimi ya da herkese açık kayıt geldiğinde.
- İşletmeci sayısı ya da kurum açma sıklığı komutla yürütülemeyecek kadar arttığında.
- "Kim, ne zaman davet edildi" ekranı istendiğinde: silinen satır yerine durum.
