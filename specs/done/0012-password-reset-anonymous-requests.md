# Spec 0012 — Oturumsuz parola yenileme istekleri (mini)

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Self-critique: done
- Sensitive area: Kimlik doğrulama ve RBAC
- Source: plan 0011 (Parola yenileme bağlantısı), adım 0 ve Risks 1; aslidurucan'ın 2027-01-02 tarihli plan onayı (`feature/0011-password-reset-link`, `5878d46`)
- Design: n/a (ekranda değişiklik yok)
- Supersedes: 0010/CB-4 (yalnız oturumsuz istek listesine girebilecek iki ad eklenir; "liste dışı her şey reddedilir" kuralı aynen kalır)

## Intent
Parola yenileme bağlantısı (spec 0011), parolasını unutan kişinin giriş yapmadan yeni parola belirlemesini getirir.
Bugün oturumsuz yalnız giriş, oturum tazeleme, çıkış ve iki davet isteği çalışabilir. Bu iş, listeye girebilecek iki parola yenileme isteğini adıyla belirler.
Liste hassas olduğu için değişiklik özellikten önce ve ayrı onayla girer.

## Changed behavior
- [x] CB-1 — Oturumsuz çalışabilecek istekler adıyla sınırlı bir izin listesidir:
  - Bugünkü beş istek (`LoginCommand`, `RefreshCommand`, `LogoutCommand`, `PreviewInvitationQuery`, `AcceptInvitationCommand`) zorunludur; biri eksilirse test kırmızıya düşer.
  - Bunlara yalnız `PreviewPasswordResetQuery` ve `CompletePasswordResetCommand` eklenebilir; ikisinin yokluğu testi düşürmez. Başka bir istek oturumsuz yapılırsa test kırmızıya düşer.
- [x] CB-2 — `docs/security.md`, iki isteği ve oturumsuz uçlarını (`POST /api/password-resets/preview`, `POST /api/password-resets/complete`) adıyla yazar ve spec 0011 ile geleceklerini belirtir.

## Preserved behavior
- [x] PB-1 — Uygulamanın davranışı değişmez: yeni istek, uç ya da izin eklenmez; yetki matrisi aynı kalır ve var olan her uç dört role bugünkü yanıtı verir.
- [x] PB-2 — Bugün oturum isteyen her uç oturumsuz istekte yine 401 döner. Erişim kuralı tanımlanmamış istek yine reddedilir.
- [x] PB-3 — `./scripts/check --fast`, `./scripts/check` ve CI yeşildir. Değişen tek test beklentisi CB-1'deki listedir.

## Out of scope
- İki parola yenileme isteğinin, uçlarının, ekranlarının ve sınırlarının kendisi (spec 0011). Bu iş tek başına kullanıcıya yeni bir işlev açmaz.
- Listenin kalıcı hâli: iki istek bugün kodda olmadığı için CB-1 onları zorunlu tutamaz. Spec 0011, istekleri eklediğinde testi yedi adla tam eşitliğe döndürür (plan 0011, adım 3). Spec 0011 iptal edilirse test ayrı bir işle beş adla tam eşitliğe döner.
- Bağlantı üretme ucu: oturum ve `users.write` ister, oturumsuz listeye girmez.

## Definition of Done
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [x] Spec moved to `specs/done/` (immutable there)

## Scorecard (fill at ship)
| Metric | Value |
|---|---|
| Fix rounds | 0 |
| Review findings: real / noise / deferred | 0 / 1 / 0 (review 1; VERIFY 1 bulgusuz) |
| Weighted token cost (`./scripts/tokens NNNN`) | 982.366 (ship anında; birleştirme sonrası ve hiçbir spec'e bağlanamayan kullanım hariç) |
