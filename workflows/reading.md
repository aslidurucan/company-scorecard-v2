# Başlangıç okuması

Her segmentin oturum başında okuyacağı dosyalar yalnız burada listelenir (spec 0007). Rol kartları ve
prompt'lar bu listeye bağlanır; bir komut `docs/` ya da bir dosyayı okutuyorsa hangi bölümün okunacağını bu liste söyler.

- `§` varsa yalnız o bölümler okunur; yoksa dosyanın tamamı.
- Segmentin kendi girdileri (spec, plan, diff, check çıktısı) listede değildir, her zaman okunur.
- **Listede olmayan belge**, yalnız iş onu gerektirdiğinde ve yalnız gereken bölümüyle okunur: önce başlıklara bakılır (`grep -n '^## '`). Liste bir okuma yasağı değildir; emin değilsen bölümü oku.
- Daha az okumak hiçbir kuralı, kapıyı ya da kontrolü kaldırmaz.

## ANALYZE
- `AGENTS.md`
- `docs/roles/analyst.md`
- `workflows/segments.md` § Contract (every segment) § The five segments
- `prompts/clarify.md`
- `prompts/spec.md`
- `docs/domain.md`
- `docs/architecture.md` § Modules / components and ownership § Deliberately out of scope
- `specs/TEMPLATE.md`

Gerekince: `specs/TEMPLATE-mini.md` (CHANGE hattı, `specs/TEMPLATE.md` yerine).

## PLAN
- `AGENTS.md`
- `docs/roles/developer.md`
- `workflows/segments.md` § Contract (every segment) § The five segments
- `prompts/plan.md`
- `docs/architecture.md`
- `docs/conventions.md`
- `docs/security.md`
- `docs/testing.md` § The contract § Frameworks & layout § What must be tested § Test layers § Two speeds, one contract
- `specs/plans/TEMPLATE.md`

Gerekince: `docs/testing.md` § Resource hygiene (`scripts/check.conf` değişecekse) ve § Protected-tests rule (var olan bir beklenti değişecekse); `docs/domain.md` içinde spec'in andığı BR'ler.

## BUILD
- `AGENTS.md`
- `docs/roles/developer.md`
- `workflows/segments.md` § Contract (every segment) § The five segments
- `prompts/build.md`
- `docs/conventions.md`
- `docs/security.md`

Gerekince: `docs/testing.md` § Protected-tests rule (kırmızı test), § Determinism, § Resource hygiene; `docs/git.md` § Commits; `docs/architecture.md` § Forbidden dependencies (make them testable).

## REVIEW
- `AGENTS.md`
- `docs/roles/reviewer.md`
- `workflows/segments.md` § Contract (every segment) § The five segments
- `prompts/review.md`
- `docs/conventions.md`
- `docs/security.md`
- `docs/architecture.md` § Modules / components and ownership § Communication rules § Forbidden dependencies (make them testable)

Gerekince: `workflows/segments.md` § The chainer (tek geçişli inceleme istenmişse); `docs/domain.md` içinde spec'in andığı BR'ler; `docs/testing.md` § Protected-tests rule (test değişmişse).

## VERIFY
- `AGENTS.md`
- `docs/roles/qa.md`
- `workflows/segments.md` § Contract (every segment) § The five segments
- `prompts/verify.md`

Gerekince: `docs/testing.md` § Evidence for UI criteria (ekran varsa) ve § Evidence policy.

## Boyut
Bayt; "önce", 2026-12-27'de (`5b18abd`) aynı dosyaların tamamı. `tools/process/process-rules.test.mjs` "sonra"yı hesaplar ve hiçbir segmentin "önce"yi geçmediğini sınar.

| Segment | Önce | Sonra |
|---|---|---|
| ANALYZE | 41658 | 33993 |
| PLAN | 62720 | 52693 |
| BUILD | 36402 | 35463 |
| REVIEW | 46515 | 42251 |
| VERIFY | 18064 | 15436 |

Zinciri yürüten oturum (`/new-feature`) bunlara ek olarak `workflows/segments.md` dosyasının "The chainer" bölümünü okur.
