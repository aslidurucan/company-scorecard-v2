# Spec 0010 — Kullanıcı yönetimi yazma izni ve oturumsuz davet istekleri (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0010-plan.md`
- Self-critique: done
- Sensitive area: Kimlik doğrulama ve RBAC
- Source: spec 0008 (Kurum açma ve davet) Requirement 3 ve 5, plan 0008 adım 0; aslidurucan'ın 2026-12-27 tarihli plan onayı
- Design: n/a (ekranda değişiklik yok)
- Supersedes: 0003/AC-5 (yalnız izin listesine eklenen bir hücre ve oturumsuz istek listesine girebilecek iki ad; "liste dışı her şey reddedilir" kuralı aynen kalır)

## Intent
Kurum açma ve davet (spec 0008), Sahip'in ekibini davet etmesini ve davet edilenin giriş yapmadan hesabını etkinleştirmesini getirir.
Bugün yetki matrisinde kullanıcı yönetimi için yalnız okuma izni var, oturumsuz da yalnız giriş, oturum tazeleme ve çıkış yapılabiliyor.
Bu iş yazma iznini (`users.write`) yalnız Sahip'e verir ve oturumsuz çalışabilecek iki davet isteğini adıyla belirler. İki liste de hassas olduğu için değişiklik özellikten önce ve ayrı onayla girer.

## Changed behavior
- [ ] CB-1 — `users.write` izni vardır ve yalnız Sahip'te bulunur; Satış, Finans, Görüntüleyici ve tanınmayan rol onu almaz.
- [ ] CB-2 — Sahip giriş yapınca ve oturumu tazelenince profildeki izin listesinde `users.write` de bulunur; diğer üç rolün listesi bugünküyle aynıdır.
- [ ] CB-3 — İstemcinin izin listesi `users.write` kodunu tanır; kod sunucudakiyle aynıdır.
- [ ] CB-4 — Oturumsuz çalışabilecek istekler adıyla sınırlı bir izin listesidir:
  - `LoginCommand`, `RefreshCommand` ve `LogoutCommand` listede zorunludur; biri eksilirse test kırmızıya düşer.
  - Bunlara yalnız `PreviewInvitationQuery` ve `AcceptInvitationCommand` eklenebilir. Başka bir istek oturumsuz yapılırsa test kırmızıya düşer.
- [ ] CB-5 — `docs/security.md` yeni durumu anlatır: Sahip'in "Ayarlar / Kullanıcılar" hücresi "okuma + yazma" olur; oturumsuz iki istek ve uçları (`POST /api/invitations/preview`, `POST /api/invitations/accept`) adıyla yazılır ve spec 0008 ile geleceği belirtilir.

## Preserved behavior
- [ ] PB-1 — Dört rolün bugünkü bütün izinleri ve bu izinlerin kodları aynen kalır; Sahip'e eklenen `users.write` dışında hiçbir rol yeni izin almaz.
- [ ] PB-2 — Var olan her uç dört role bugünkü yanıtı verir; yeni uç eklenmez. Kullanıcılar listesi ve ayrıntısı yalnız Sahip'e açıktır.
- [ ] PB-3 — Bugün oturum isteyen her uç oturumsuz istekte yine 401 döner. Erişim kuralı tanımlanmamış istek yine reddedilir.
- [ ] PB-4 — Menü ve ekranlar dört rolde bugünküyle aynıdır.
- [ ] PB-5 — `./scripts/check --fast`, `./scripts/check` ve CI yeşildir. Değişen testlerde yalnız `users.write` beklentisi eklenir; tek istisna, CB-4'te tanımlanan oturumsuz istek listesidir.

## Out of scope
- Davet uçları, ekranları, tabloları, IP sınırı ve iki davet isteğinin kendisi (spec 0008). Bu iş tek başına kullanıcıya yeni bir işlev açmaz.
- Rol değiştirme ve devre dışı bırakma (spec 0009).
- Diğer yazma izinleri (iş, gider).
- Oturumsuz listenin kalıcı hâli: iki davet isteği bugün kodda olmadığı için CB-4 onları zorunlu tutamaz. Spec 0008, istekleri eklediğinde testi beş adla tam eşitliğe döndürür (plan 0008, adım 5). Spec 0008 iptal edilirse test üç adla tam eşitliğe, `users.write` da ayrı bir işle geri alınır.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)

## Scorecard (fill at ship)
| Metric | Value |
|---|---|
| Fix rounds | 1 (yalnız plan kaydı) |
| Review findings: real / noise / deferred | 3 / 1 / 3 (review 1–2 ve VERIFY 1; ertelenenler B-23 ve B-24) |
| Weighted token cost (`./scripts/tokens NNNN`) | 3.037.011 (ship anında; birleştirme sonrası ve hiçbir spec'e bağlanamayan kullanım hariç) |
