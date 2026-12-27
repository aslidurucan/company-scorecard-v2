import { test } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const ROOT = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', '..')
const read = (f) => fs.readFileSync(path.join(ROOT, f), 'utf8').replaceAll('\r', '')
const section = (text, title) => {
  const at = `\n${text}`.indexOf(`\n## ${title}\n`)
  if (at < 0) return null
  const rest = text.slice(at)
  const end = rest.indexOf('\n## ', 3)
  return end < 0 ? rest : rest.slice(0, end + 1)
}

// --- AC-6: workflows/reading.md ---
const SEGMENTS = ['ANALYZE', 'PLAN', 'BUILD', 'REVIEW', 'VERIFY']
// Süreç değişmeden önceki boyutlar (5b18abd), depodan elle kaydedildi: liste kendi sınırını gevşetemez.
const BEFORE = { ANALYZE: 41658, PLAN: 62720, BUILD: 36402, REVIEW: 46515, VERIFY: 18064 }
const listed = (segment) => section(read('workflows/reading.md'), segment).split('\n')
  .filter((l) => l.startsWith('- '))
  .map((l) => {
    const [, file, rest] = /^- `([^`]+)`(.*)$/.exec(l) ?? assert.fail(`okunamayan satır: ${l}`)
    return { file, sections: rest.split('§').slice(1).map((s) => s.trim()) }
  })

test('AC-6 listedeki her dosya ve bölüm var, hiçbir segment büyümedi', () => {
  const doc = read('workflows/reading.md')
  const after = {}
  for (const s of SEGMENTS) {
    let bytes = 0
    for (const { file, sections } of listed(s)) {
      assert.ok(fs.existsSync(path.join(ROOT, file)), `${s}: ${file} yok`)
      const parts = sections.length ? sections.map((x) => section(read(file), x) ?? assert.fail(`${s}: ${file} § ${x} yok`)) : [read(file)]
      for (const p of parts) bytes += Buffer.byteLength(p)
    }
    after[s] = bytes
    assert.ok(bytes <= BEFORE[s], `${s}: ${bytes} > ${BEFORE[s]}`)
  }
  for (const s of SEGMENTS) assert.ok(doc.includes(`| ${s} | ${BEFORE[s]} | ${after[s]} |`), `boyut tablosu eski: ${JSON.stringify(after)}`)
  // "Gerekince" satırlarının andığı bölümler de gerçektir.
  for (const m of doc.matchAll(/`([\w/.-]+\.md)` § ([^§`]+?)(?= §|;| \(|\.\n| ve §)/g)) {
    assert.ok(read(m[1]).includes(`\n## ${m[2].trim()}`), `${m[1]} § ${m[2]}`)
  }
})

test('AC-6 okuma cümleleri listeyle çelişmez', () => {
  const list = Object.fromEntries(SEGMENTS.map((s) => [s, listed(s).map((x) => x.file)]))
  // Rol kartları ve plan prompt'u listeye bağlanır.
  for (const [f, s] of [['docs/roles/analyst.md', 'ANALYZE'], ['docs/roles/developer.md', 'PLAN or BUILD'], ['docs/roles/reviewer.md', 'REVIEW'], ['docs/roles/qa.md', 'VERIFY'], ['prompts/plan.md', 'PLAN']]) {
    assert.match(read(f).replace(/\s+/g, ' '), new RegExp(`${s} list in \`?workflows/reading\\.md`), f)
  }
  assert.doesNotMatch(read('docs/roles/developer.md'), /all `docs\/`/)
  // Segment komutlarının okuttuğu her dosya, o segmentin listesindedir.
  for (const s of SEGMENTS) {
    const text = read(`.claude/commands/${s.toLowerCase()}.md`)
    const lead = /Read ([\s\S]*?)\. /.exec(text.replace(/\n/g, ' '))[1]
    const names = lead.match(/[\w/-]+\.md/g) ?? []
    assert.ok(names.length > 0, s)
    for (const f of names) assert.ok(list[s].includes(f), `/${s.toLowerCase()} okutuyor, listede yok: ${f}`)
  }
  const agent = read('.claude/agents/reviewer.md').replace(/\s+/g, ' ')
  for (const f of /Read that file, (.*?), and follow/.exec(agent)[1].match(/[\w/-]+\.md/g)) assert.ok(list.REVIEW.includes(f), f)
})

// --- AC-5: devir. Kararı gerçek gate yazar, sonraki adımı gerçek status dosyalardan söyler. ---
function workspace(t, approvals) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'devir-'))
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }))
  const put = (f, text) => { fs.mkdirSync(path.dirname(path.join(dir, f)), { recursive: true }); fs.writeFileSync(path.join(dir, f), text) }
  const run = (cmd, ...args) => {
    const r = spawnSync(cmd, args, { cwd: dir, encoding: 'utf8' })
    return { rc: r.status, out: r.stdout + r.stderr }
  }
  const git = (...a) => { const r = run('git', '-c', 'user.name=Deneme', '-c', 'user.email=deneme@example.invalid', ...a); assert.equal(r.rc, 0, r.out); return r.out.trim() }
  const commit = (m) => { git('add', '-A'); git('commit', '-qm', m) }
  const next = () => JSON.parse(run('sh', 'scripts/status', '--json').out).rows.find((r) => r.spec === '0101')
  const gate = (...a) => { const r = run('sh', 'scripts/gate', ...a); assert.equal(r.rc, 0, r.out) }
  const edit = (f, from, to) => { const s = fs.readFileSync(path.join(dir, f), 'utf8'); assert.ok(s.includes(from), from); put(f, s.replace(from, () => to)) }
  for (const s of ['status', 'gate', 'doctor']) put(`scripts/${s}`, fs.readFileSync(path.join(ROOT, 'scripts', s), 'utf8'))
  for (const s of ['status', 'gate', 'doctor']) fs.chmodSync(path.join(dir, 'scripts', s), 0o755)
  put('AGENTS.md', `# AGENTS.md\n\n**Mode: lite**\n**Approvals: ${approvals}**\n`)
  put('specs/backlog.md', '# Backlog\n')
  put('app.txt', 'v1\n')
  put('specs/active/0101-demo.md', ['# Spec 0101 — demo', '', '- Status: Draft', '- Mode: lite', '- Plan: `specs/plans/0101-plan.md`', '- Self-critique: done', '',
    '## Intent', 'Demo.', '', '## Requirements', '1. Çalışır.', '', '## Constraints & out of scope', '- Sensitive area: none', '', '## Acceptance criteria', '- [ ] AC-1 — çalışır', ''].join('\n'))
  git('init', '-q')
  git('config', 'user.name', 'Deneme')
  git('config', 'user.email', 'deneme@example.invalid')
  commit('spec')
  const plan = () => {
    put('specs/plans/0101-plan.md', ['# Plan 0101 — demo', '', '- Spec: `specs/active/0101-demo.md`', '- Status: Awaiting approval', '- Approved by / on: —', '',
      '## Files to change or add', '- app.txt', '', '## Ordered steps', '1. app.txt', '', '## Plan check', '', '## Build evidence', '', '## Amendments', '', '## Triage', ''].join('\n'))
    commit('plan')
  }
  const build = () => {
    edit('specs/active/0101-demo.md', 'Status: Approved', 'Status: In progress')
    put('app.txt', 'v2\n')
    commit('feat: x [plan 0101/1]')
    edit('specs/plans/0101-plan.md', '## Build evidence\n', `## Build evidence\nCHECK GREEN (full, 1 steps, 1 s) @${git('rev-parse', '--short', 'HEAD')}\n`)
    commit('kanıt')
  }
  return { put, commit, next, gate, plan, build }
}

test('AC-5 her insan kapısından sonra status, yalnız dosyalardan doğru adımı söyler', (t) => {
  const w = workspace(t, 'human')
  assert.equal(w.next().stage, 'ANALYZE')
  w.gate('approve-spec', '0101')
  assert.equal(w.next().stage, 'PLAN')
  w.plan()
  w.gate('approve-plan', '0101')
  assert.equal(w.next().stage, 'BUILD')
  w.build()
  assert.equal(w.next().stage, 'REVIEW')
  w.gate('triage', '0101', '--review', '--finding', 'M-1 app.txt:1 yanlış değer', 'real', 'fix-1')
  assert.equal(w.next().stage, 'FIX ROUND')
  w.put('app.txt', 'v3\n')
  w.commit('fix: m-1 [plan 0101/fix-1]')
  assert.equal(w.next().stage, 'REVIEW')
  w.gate('triage', '0101', '--review')
  assert.equal(w.next().stage, 'VERIFY')
})

test('AC-5 auto kapısı insan beklemez, devir istemez', (t) => {
  const w = workspace(t, 'auto')
  w.gate('approve-spec', '0101')
  w.plan()
  w.gate('triage', '0101', '--plan', '--auto')
  w.gate('approve-plan', '0101', '--auto')
  assert.equal(w.next().stage, 'BUILD')
  assert.match(flat('workflows/segments.md'), /A gate that `auto` decides makes no stop and no handoff/)
})

// --- Kural metinleri ---
const flat = (f) => read(f).replace(/\s+/g, ' ')
const COPIES = ['.claude/commands/new-feature.md', 'adapters/claude-code/.claude/commands/new-feature.md', 'adapters/codex/skills/new-feature/SKILL.md',
  'adapters/cursor/commands/new-feature.md', 'adapters/github-copilot/prompts/new-feature.prompt.md']

test('AC-5 devir kuralı segments.md ve beş /new-feature kopyasında', () => {
  const s = flat('workflows/segments.md')
  for (const x of ['`/new-feature NNNN` (folder: <path>, branch: <branch>)', 'The human may say to go on here; then go on.',
    'with a four-digit number never opens a spec', '`git worktree list`']) assert.ok(s.includes(x), x)
  for (const f of COPIES) {
    assert.match(flat(f), /hand over to a new session with the one command `[/$]new-feature NNNN` and stop, unless the human says to go on here/, f)
    assert.match(flat(f), /a four-digit number never opens a new spec/, f)
  }
})

test('AC-7 tasarruf adım atlatmaz; sekiz değişmez kural yerinde', () => {
  assert.match(flat('workflows/segments.md'), /Saving tokens is never a reason to skip a step, a gate, a review, a test or a full check\./)
  const rules = section(read('AGENTS.md'), 'Invariant rules (these survive bootstrap — never delete or weaken them)')
  assert.equal(rules.match(/^\d\. \*\*/gm).length, 8)
})

test('AC-9 iki şablonda maliyet satırı var, ship adımı onu ister, karşılaştırma backlog\'da', () => {
  for (const f of ['specs/TEMPLATE.md', 'specs/TEMPLATE-mini.md']) assert.match(read(f), /^\| Weighted token cost \(`\.\/scripts\/tokens NNNN`\) \| \|$/m, f)
  assert.match(flat('workflows/feature-development.md'), /fill the scorecard, its weighted token cost included/)
  assert.match(read('specs/backlog.md'), /^- (~~)?\*\*B-19\*\*.*docs\/token-cost\.md/m)
})

test('AC-11 BUILD kuralı: deneme, aynı tür, ekran yoksa istenmez, kanıt değildir', () => {
  const b = flat('prompts/build.md')
  for (const x of ['No changed screen: skip this step', 'in a real browser', 'could not save, conflict, not found, no permission', 'with the keyboard only',
    'where the focus is after every response', 'never evidence: REVIEW and VERIFY run unchanged', 'the same kind of fault in every screen this work changed',
    'outside the approved scope is not fixed']) assert.ok(b.includes(x), x)
  assert.match(flat('workflows/feature-development.md'), /changed screens tried in a real browser/)
})

test('AC-12 bekleme kuralı metinde', () => {
  const s = flat('workflows/segments.md')
  for (const x of ['is reported once', 'one message with every result, none dropped in the summary, and one decision', 'a red CI run, a Critical finding, something only the human can do',
    'TRIAGE still waits for CI\'s full green']) assert.ok(s.includes(x), x)
  assert.match(flat('prompts/review.md'), /A Critical finding is not held until the report is complete/)
  assert.match(flat('prompts/review.md'), /the next round reviews that part in full with the fix diff, and VERIFY does not start before it is done/)
  assert.match(flat('workflows/feature-development.md'), /in full, whatever a review cut short by a Critical finding left unreviewed/)
  assert.ok(s.includes('a segment run alone stops at its handoff'))
  // M-3: inceleme başladıktan sonra gelen kod da bağımsız incelenir.
  assert.ok(s.includes("every BUILD commit pushed after the review started goes to the independent reviewer before TRIAGE, its result in the same one message"))
  assert.match(flat('prompts/review.md'), /name the reviewed commit \(SHA\)/)
  // L-7: yarıda kesilen incelemenin kalanı, belge istisnasından önce gelir.
  assert.match(flat('workflows/feature-development.md'), /unless a review cut short left a part unreviewed: that part is reviewed first/)
  assert.ok(s.includes('unless a review cut short left a part unreviewed'))
  // L-8: yeniden inceleme de CI ile birlikte başlar; doğrudan VERIFY'a giden tur tam yeşili bekler.
  assert.ok(s.includes("after BUILD's push or a fix round's push"))
  assert.match(flat('prompts/build.md'), /A re-review starts beside CI's full run of the pushed fix; a round that goes straight to VERIFY waits for the full green/)
  assert.equal(flat('workflows/feature-development.md').split('Joined waits').length - 1, 2)
})
