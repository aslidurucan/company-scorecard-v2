# Spec 0005 — Teklif yazma izni (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Self-critique: done
- Sensitive area: Kimlik doğrulama ve RBAC
- Source: spec 0004 (Teklif Hattı) Requirement 4 ve plan 0004 adım 0; aslidurucan'ın 2026-12-26 tarihli plan onayı
- Design: n/a (ekranda değişiklik yok)
- Supersedes: 0003/AC-5 (yalnız izin listesine eklenen iki hücre; "liste dışı her şey reddedilir" kuralı aynen kalır)

## Intent
Teklif Hattı (spec 0004) teklif açmayı ve değiştirmeyi getirir, ama yetki matrisinde bugün yalnız teklif okuma izni var.
Bu iş, `docs/security.md` matrisinde zaten yazılı olan teklif yazma iznini (`quotes.write`) Sahip ve Satış rollerine verir.
Matris hassas bir izin listesi olduğu için bu ekleme özellikten önce ve ayrı onayla girer.

## Changed behavior
- [ ] CB-1 — `quotes.write` izni vardır ve yalnız Sahip ile Satış'ta bulunur; Finans, Görüntüleyici ve tanınmayan rol onu almaz.
- [ ] CB-2 — Sahip ya da Satış giriş yapınca ve oturumu tazelenince profildeki izin listesinde `quotes.write` de bulunur; Finans ve Görüntüleyici'nin listesi bugünküyle aynıdır.
- [ ] CB-3 — İstemcinin izin listesi `quotes.write` kodunu tanır; kod sunucudakiyle aynıdır.

## Preserved behavior
- [ ] PB-1 — Dört rolün bugünkü bütün izinleri ve bu izinlerin kodları aynen kalır; hiçbir rol `quotes.write` dışında yeni izin almaz.
- [ ] PB-2 — Var olan her uç dört role bugünkü yanıtı verir: Karne dört role açık, Kullanıcılar yalnız Sahip'e açık.
- [ ] PB-3 — Menü ve ekranlar dört rolde bugünküyle aynıdır; Teklif Hattı "Yakında" kalır.
- [ ] PB-4 — `./scripts/check --fast`, `./scripts/check` ve CI yeşildir. Değişen testlerde yalnız `quotes.write` beklentisi eklenir, hiçbir beklenti silinmez ya da gevşetilmez.

## Out of scope
- Teklif uçları, ekranları ve tabloları (spec 0004). Bu iş tek başına kullanıcıya yeni bir işlev açmaz.
- Satış'ın yalnız kendi tekliflerini görmesi ve yazması: izin işlevi açar, kayıt sınırını spec 0004 uygular.
- Diğer yazma izinleri (iş, gider, kullanıcı).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
