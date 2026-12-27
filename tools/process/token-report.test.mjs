import { test } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { measure, toolSignals, weigh } from './token-report.mjs'

const HERE = path.dirname(fileURLToPath(import.meta.url))
const TOOL = path.join(HERE, 'token-report.mjs')
const RATES = JSON.parse(fs.readFileSync(path.join(HERE, 'token-rates.json'), 'utf8'))
const BASIC = path.join(HERE, 'fixtures', 'basic')
const run = (...args) => spawnSync(process.execPath, [TOOL, ...args], { encoding: 'utf8' })

// --- sahte oturum: dakika ve dal elle verilir, her yanıt 1 girdi token'ıdır ---
const at = (min) => new Date(Date.UTC(2026, 0, 5, 8, min)).toISOString()
const ctx = (branch) => ({ cwd: 'C:\\demo\\app', gitBranch: branch })
const human = (min, text, branch = 'main') => ({ type: 'user', origin: { kind: 'human' }, timestamp: at(min), ...ctx(branch), message: { content: text } })
const command = (min, name, args = '', branch = 'main') =>
  human(min, `<command-message>${name}</command-message>\n<command-name>/${name}</command-name>\n<command-args>${args}</command-args>`, branch)
const auto = (min, text, extra = {}) => ({ type: 'user', timestamp: at(min), ...ctx('main'), message: { content: text }, ...extra })
const reply = (min, id, branch = 'main', ...tools) => ({
  type: 'assistant', timestamp: at(min), ...ctx(branch),
  message: {
    id, model: 'claude-opus-5-6', content: tools,
    usage: { input_tokens: 1, output_tokens: 0, cache_creation_input_tokens: 0, cache_read_input_tokens: 0, speed: 'standard', inference_geo: 'global' },
  },
})
let toolNo = 0
const bash = (cmd, id = `t${++toolNo}`) => ({ type: 'tool_use', id, name: 'Bash', input: { command: cmd } })
const write = (file) => ({ type: 'tool_use', id: `t${++toolNo}`, name: 'Write', input: { file_path: file } })

function folder(t, files) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'tokens-'))
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }))
  for (const [name, body] of Object.entries(files)) {
    const f = path.join(dir, name)
    fs.mkdirSync(path.dirname(f), { recursive: true })
    fs.writeFileSync(f, typeof body === 'string' ? body : body.map((r) => JSON.stringify(r)).join('\n') + '\n')
  }
  return dir
}
// Spec başına yanıt sayısı: { '0101': 2, none: 1 }
function calls(t, records, more = {}) {
  const { specs } = measure({ dirs: [folder(t, { 's.jsonl': records, ...more })], rates: RATES })
  return Object.fromEntries([...specs].map(([k, s]) => [k, s.total.calls]))
}

test('AC-1 alanlar ve ağırlıklı maliyet elle hesaplanan değerle aynı; tekrarlanan yanıt bir kez, son değeriyle', () => {
  // m1: ilk satırda çıktı 1, son satırda 200. Ağırlık: 10 + 2×1000 + 5×200 = 3010
  // m2: 20 + 2×400 + 0,05×1000 + 5×100 = 1370 · m3 (alt ajan): 5 + 1,25×800 + 0,05×2000 + 5×40 = 1305
  const r = run('--dir', BASIC, '0101')
  assert.equal(r.status, 0, r.stderr)
  assert.match(r.stdout, /^\| Ana oturumlar \| 2 \| 30 \| 1\.400 \| 1\.000 \| 300 \| 1\.420 \| 4\.380 \|$/m)
  assert.match(r.stdout, /^\| Alt ajanlar \| 1 \| 5 \| 800 \| 2\.000 \| 40 \| 2\.805 \| 1\.305 \|$/m)
  assert.match(r.stdout, /^\| \*\*Toplam\*\* \| 3 \| 35 \| 2\.200 \| 3\.000 \| 340 \| 2\.805 \| 5\.685 \|$/m)
  assert.match(r.stdout, /Oranlar: https:\/\/platform\.claude\.com\/\S+, 2026-12-27\./)
  assert.match(r.stdout, /claude-opus-5-6: girdi 1 · yazma 5 dk 1,25 · yazma 1 saat 2 · okuma 0,05 · çıktı 5/)
})

test('AC-1 başka model, hızlı mod, bölge ve uzun istem fiyatı Opus 5.6 girdisine oranlanır', () => {
  const u = { input: 100, write5m: 0, write1h: 0, read: 0, output: 10, speed: 'standard', geo: 'global' }
  const total = (m, x) => { const w = weigh(m, x, RATES); return +(w.input + w.write + w.read + w.output).toFixed(6) }
  assert.equal(total('claude-opus-5-6', u), 150)
  assert.equal(total('claude-sonnet-5-6', u), 75)
  assert.equal(total('claude-opus-5-6', { ...u, speed: 'fast' }), 300)
  assert.equal(total('claude-opus-5-6', { ...u, geo: 'us' }), 165)
  assert.equal(total('claude-haiku-5-5', { ...u, input: 100000, output: 0 }), 2500)   // eşik dahil değil
  assert.equal(total('claude-haiku-5-5', { ...u, input: 100001, output: 0 }), 12500.125)
})

test('AC-2 iki spec, dal ikisinden de farklı', (t) => {
  assert.deepEqual(calls(t, [
    command(0, 'new-feature', '0101', 'feature/0103-x'), reply(1, 'a', 'feature/0103-x'), reply(2, 'b', 'feature/0103-x'),
    command(3, 'build', '0102', 'feature/0103-x'), reply(4, 'c', 'feature/0103-x'),
  ]), { '0101': 2, '0102': 1 })
})

test('AC-2 işaretler: gate, commit, spec dosyasına yazma, dal geçişi; yalnız okumak işaret değildir', (t) => {
  assert.deepEqual(calls(t, [human(0, 'x'), reply(1, 'a', 'main', bash('./scripts/gate triage 0101 --plan --auto')), reply(2, 'b')]), { '0101': 2 })
  assert.deepEqual(calls(t, [human(0, 'x'), reply(1, 'a', 'main', bash('git commit -m "feat: x [plan 0101/2]"'))]), { '0101': 1 })
  assert.deepEqual(calls(t, [human(0, 'x'), reply(1, 'a', 'main', write('C:\\demo\\app\\specs\\active\\0101-a.md'))]), { '0101': 1 })
  assert.deepEqual(calls(t, [human(0, 'x'), reply(1, 'a', 'main', bash('cat > specs/plans/0101-plan.md <<E'))]), { '0101': 1 })
  assert.deepEqual(calls(t, [human(0, 'x'), reply(1, 'a'), reply(2, 'b', 'feature/0101-a'), reply(3, 'c', 'main')]), { '0101': 3 })
  assert.deepEqual(calls(t, [
    human(0, 'spec 0102 nasıldı?'),
    reply(1, 'a', 'main', bash('cat specs/done/0102-b.md specs/plans/0102-plan.md; git log --grep "[plan 0102/1]"')), reply(2, 'b'),
  ]), { none: 2 })
})

test('AC-2 başka dosyaya yazılan ya da aranan metindeki numara işaret değildir', () => {
  const signals = (cmd) => { const s = toolSignals(bash(cmd)); return [s.specs, s.ship, s.number] }
  const none = [[], null, false]
  assert.deepEqual(signals("cat > notes.md <<'E'\n./scripts/gate ship 0102\ngit commit -m '[plan 0102/1]'\ncat > specs/active/0102-b.md\n./scripts/number spec\nE\necho bitti"), none)
  assert.deepEqual(signals('cat <<-E >> x.md\n\t./scripts/gate ship 0102\n\tE'), none)
  assert.deepEqual(signals("grep -rn 'scripts/gate triage 0102' docs"), none)
  assert.deepEqual(signals("grep -rn 'scripts/number spec' docs"), none)
  // Komutun kendisi işaret olmayı sürdürür: yazma hedefi, sonraki komut, heredoc'la verilen commit iletisi.
  assert.deepEqual(signals("cat > specs/plans/0102-plan.md <<'E'\n./scripts/gate ship 0103\nE"), [['0102'], null, false])
  assert.deepEqual(signals("cat > x <<'E'\nmetin\nE\ncd ../w && ./scripts/gate ship 0102"), [['0102'], '0102', false])
  assert.deepEqual(signals("git commit -m \"$(cat <<'E'\nfeat: x [plan 0102/1]\nE\n)\""), [['0102'], null, false])
  assert.deepEqual(signals('if ! sh C:/w/scripts/gate triage 0102 --review; then :; fi'), [['0102'], null, false])
  assert.deepEqual(signals("cat > /tmp/m <<'E'\nfeat: x [plan 0102/1]\nE\ngit commit -F /tmp/m"), [['0102'], null, false])
  assert.deepEqual(signals("cat > /tmp/n <<'E'\n[plan 0103/1]\nE\ngit commit -F /tmp/m"), none)
  assert.deepEqual(signals("git commit \\\n  -F - <<'E'\nfeat: x [plan 0102/1]\nE"), [['0102'], null, false])
  // Kapanışı olmayan << heredoc değildir: sonraki komutlar okunur.
  assert.deepEqual(signals('n=$((1<<k))\n./scripts/gate ship 0102'), [['0102'], '0102', false])
  assert.deepEqual(signals("grep '<<EOF' a.sh\n./scripts/gate ship 0102"), [['0102'], '0102', false])
  assert.deepEqual(signals('env A=1 ./scripts/gate ship 0102'), [['0102'], '0102', false])
  assert.deepEqual(signals('sh -x scripts/gate ship 0102'), [['0102'], '0102', false])
  assert.deepEqual(signals('timeout 60 ./scripts/gate triage 0102 --review'), [['0102'], null, false])
  assert.deepEqual(signals('A=1 B="x y" ./scripts/gate ship 0102'), [['0102'], '0102', false])
  assert.deepEqual(signals('N=$(timeout 40 ./scripts/number spec)'), [[], null, true])
  assert.deepEqual(signals('n=$(./scripts/number spec)'), [[], null, true])
})

test('AC-2 kural 2: önceki işaret farklıysa turun ilk işaretine kadarki yanıtlar bağlanamaz', (t) => {
  assert.deepEqual(calls(t, [
    command(0, 'plan', '0101'), reply(1, 'a'),
    human(2, 'x'), reply(3, 'b'), reply(4, 'c', 'main', bash('./scripts/gate triage 0102 --review')), reply(5, 'd'),
  ]), { '0101': 1, none: 1, '0102': 2 })
})

test('AC-2 tek yanıtta iki spec işareti kesin değildir', (t) => {
  assert.deepEqual(calls(t, [
    human(0, 'x'), reply(1, 'a', 'main', bash('./scripts/gate triage 0101 --review'), bash('./scripts/gate triage 0102 --review')), reply(2, 'b'),
  ]), { none: 1, '0102': 1 })
})

test('AC-2 kural 3: ship turundan sonra işaret düşer, dal da kullanılmaz', (t) => {
  const b = 'feature/0101-a'
  assert.deepEqual(calls(t, [
    command(0, 'verify', '0101', b), reply(1, 'a', b, bash('./scripts/gate ship 0101')), reply(2, 'b', b),
    human(3, 'teşekkürler', b), reply(4, 'c', b),
  ]), { '0101': 2, none: 1 })
})

test('AC-2 A-1: aynı turda ship ve başka spec\'e dönüş, yeni işaret kalır', (t) => {
  assert.deepEqual(calls(t, [
    command(0, 'verify', '0101', 'feature/0101-a'), reply(1, 'a', 'feature/0101-a', bash('./scripts/gate ship 0101')),
    reply(2, 'b', 'feature/0102-b'), human(3, 'devam', 'feature/0102-b'), reply(4, 'c', 'feature/0102-b'),
  ]), { '0101': 1, '0102': 2 })
})

test('AC-2 kural 4: numarasız iş, numarası sonraki turda belirince ona bağlanır; belirmezse bağlanamaz', (t) => {
  const start = [command(0, 'plan', '0101'), reply(1, 'a'), command(2, 'new-feature', 'yeni bir iş'), reply(3, 'b')]
  assert.deepEqual(calls(t, [
    ...start, human(4, 'olur'), reply(5, 'c', 'main', bash('./scripts/number spec', 'num')),
    auto(6, [{ type: 'tool_result', tool_use_id: 'num', content: '0102\n' }]), reply(7, 'd'),
  ]), { '0101': 1, '0102': 3 })
  assert.deepEqual(calls(t, start), { '0101': 1, none: 1 })
  assert.deepEqual(calls(t, [...start, command(4, 'fix-bug', 'hata'), reply(5, 'c'), command(6, 'plan', '0102'), reply(7, 'd')]),
    { '0101': 1, none: 2, '0102': 1 })
})

test('AC-2 kural 5: yeniden açılan oturumda dal çelişiyorsa yeni işarete kadar bağlanamaz, geri uygulanmaz', (t) => {
  const later = [human(62, 'x', 'feature/0102-b'), reply(63, 'b', 'feature/0102-b'), reply(64, 'c', 'feature/0102-b', bash('./scripts/gate triage 0101 --review'))]
  assert.deepEqual(calls(t, [command(0, 'plan', '0101'), reply(1, 'a'), ...later]), { '0101': 2, none: 1 })
  // Sınır: tam 60 dakika yeniden açılma sayılmaz; dal değişimi o zaman işarettir.
  assert.deepEqual(calls(t, [command(0, 'plan', '0101'), reply(1, 'a'), human(61, 'x', 'feature/0102-b'), reply(62, 'b', 'feature/0102-b')]),
    { '0101': 1, '0102': 1 })
  // Dal aynı spec'i söylüyorsa işaret sürer.
  assert.deepEqual(calls(t, [command(0, 'plan', '0101'), reply(1, 'a'), human(90, 'x', 'feature/0101-a'), reply(91, 'b', 'feature/0101-a')]), { '0101': 2 })
})

test('AC-2 kural 6: hiç işaret yoksa dal, dal da yoksa bağlanamaz', (t) => {
  assert.deepEqual(calls(t, [human(0, 'x', 'feature/0101-a'), reply(1, 'a', 'feature/0101-a')]), { '0101': 1 })
  assert.deepEqual(calls(t, [human(0, 'x'), reply(1, 'a')]), { none: 1 })
})

test('AC-2 A-2: görev bildirimi ve otomatik mesaj yeni tur başlatmaz', (t) => {
  // Yeni tur başlasaydı "a" önceki işaret yokken geriye bağlanamazdı.
  assert.deepEqual(calls(t, [
    human(0, 'x'), reply(1, 'a'),
    auto(2, '<task-notification>bitti</task-notification>', { origin: { kind: 'task-notification' } }),
    auto(3, '<artifact-content-authored-by-others/> not'),
    reply(4, 'b', 'main', bash('./scripts/gate triage 0101 --review')),
  ]), { '0101': 2 })
})

test('AC-2 alt ajan: görev metnindeki tek spec, yoksa toolUseId; ilk kayıt zamanı kullanılmaz', (t) => {
  const main = [
    command(0, 'plan', '0101'), reply(1, 'a'), command(10, 'plan', '0102'),
    reply(11, 'b', 'main', { type: 'tool_use', id: 'launch', name: 'Agent', input: {} }),
  ]
  // Alt ajanın kaydı, 0101 çalışılırken (dakika 1) başlamış görünür.
  const agent = (prompt, meta) => ({
    's/subagents/agent-x.jsonl': [auto(1, prompt), reply(1, 'x')],
    ...(meta ? { 's/subagents/agent-x.meta.json': JSON.stringify(meta) } : {}),
  })
  assert.deepEqual(calls(t, main, agent('incele', { toolUseId: 'launch' })), { '0101': 1, '0102': 2 })
  assert.deepEqual(calls(t, main, agent('specs/active/0101-a.md dosyasını incele', { toolUseId: 'launch' })), { '0101': 2, '0102': 1 })
  assert.deepEqual(calls(t, main, agent('specs/active/0101-a.md ve specs/done/0103-c.md', { toolUseId: 'launch' })), { '0101': 1, '0102': 2 })
  assert.deepEqual(calls(t, main, agent('incele', { toolUseId: 'yok' })), { '0101': 1, '0102': 1, none: 1 })
  assert.deepEqual(calls(t, main, agent('incele', null)), { '0101': 1, '0102': 1, none: 1 })
})

test('AC-2 iki klasör: ikisi de okunur, aynı yanıt iki kez sayılmaz, başka projenin kaydı alınmaz', (t) => {
  const s = (...ids) => [command(0, 'plan', '0101'), ...ids.map((id, i) => reply(i + 1, id))]
  const other = s('z').map((r) => ({ ...r, cwd: 'C:\\demo\\app-baska' }))
  const wt = s('b', 'c').map((r) => ({ ...r, cwd: 'c:\\demo\\app-0101\\src' }))
  const dirs = [folder(t, { 's.jsonl': s('a', 'b') }), folder(t, { 's.jsonl': wt, 'o.jsonl': other })]
  const { specs, notes } = measure({ dirs, roots: ['C:/demo/app'], rates: RATES })
  assert.equal(specs.get('0101').total.calls, 3)
  assert.equal(notes.folders, 2)
  assert.equal(notes.sessions, 2)
})

test('AC-2 kayıt yok, bozuk, eksik alan, bilinmeyen spec ya da model: neden yazılır, çıkış kodu sıfır değildir', (t) => {
  const bad = (files, spec, why) => {
    const r = run('--dir', folder(t, files), spec)
    assert.equal(r.status, 1, why)
    assert.match(r.stderr, new RegExp(why))
    assert.equal(r.stdout, '')
  }
  const ok = [command(0, 'plan', '0101'), reply(1, 'a')]
  const broken = (change) => { const x = structuredClone(ok); change(x); return { 's.jsonl': x } }
  assert.equal(run('0101').status, 1)
  bad({}, '0101', 'kayıt yok')
  bad({ 's.jsonl': '{"type":"user"\n' + JSON.stringify(ok[0]) + '\n' }, '0101', 'kayıt bozuk')
  bad({ 's.jsonl': ok }, '0999', 'spec 0999')
  bad(broken((x) => { delete x[1].message.usage.output_tokens }), '0101', 'usage.output_tokens')
  bad(broken((x) => { x[1].message.usage.cache_creation_input_tokens = 5 }), '0101', 'uyuşmuyor')
  bad(broken((x) => { delete x[0].origin }), '0101', 'origin.kind')
  bad(broken((x) => { x[1].message.model = 'claude-yeni-9' }), '0101', 'oranı bilinmeyen model: claude-yeni-9')
  assert.equal(run('--dir', BASIC, '12').status, 2)
  // Açık oturumun yarım son satırı bozuk kayıt sayılmaz, rapora yazılır.
  const live = run('--dir', folder(t, { 's.jsonl': ok.map((r) => JSON.stringify(r)).join('\n') + '\n{"type":"assi' }), '0101')
  assert.equal(live.status, 0)
  assert.match(live.stdout, /Yarım kalmış 1 son satır/)
})

test('AC-3 işaretli metin, yol ve e-posta raporda ve hatada yok', (t) => {
  const secret = ['GIZLI-CUMLE', 'C:\\ozel\\klasor\\dosya.txt', 'kisi@example.com']
  const records = [
    command(0, 'plan', '0101'), human(1, secret.join(' ')),
    { ...reply(2, 'a', 'main', bash(`cat "${secret[1]}"`)), cwd: secret[1] },
    { ...reply(3, 'b'), message: { ...reply(3, 'b').message, content: [{ type: 'text', text: secret.join(' ') }] } },
  ]
  const dir = folder(t, { 's.jsonl': records })
  const clean = (r) => { for (const s of [...secret, 'ozel', dir]) assert.ok(!(r.stdout + r.stderr).includes(s), s) }
  const good = run('--dir', dir, '--all')
  assert.equal(good.status, 0, good.stderr)
  clean(good)
  clean(run('--dir', folder(t, { 's.jsonl': `{"x":"${secret[0]}\n{}\n` }), '--all'))
  const model = structuredClone(records); model[2].message.model = secret.join(' ')
  const r = run('--dir', folder(t, { 's.jsonl': model }), '--all')
  assert.equal(r.status, 1)
  clean(r)
})

test('AC-3 scripts/tokens ağsız ve salt okunur koşar', () => {
  const sh = fs.readFileSync(path.join(HERE, '..', '..', 'scripts', 'tokens'), 'utf8')
  const docker = sh.split('\n').filter((l) => /^\s*(MSYS_NO_PATHCONV=1 )?docker /.test(l))
  assert.equal(docker.length, 1)
  assert.match(docker[0], /--network none/)
  const mounts = sh.split(/\s-v\s/).slice(1)
  assert.equal(mounts.length, 2)
  for (const m of mounts) assert.match(m, /^"\$\(host "[^"]*"\):[^"]*:ro"/)
})
