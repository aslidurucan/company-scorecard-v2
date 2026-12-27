// Spec başına token kullanımı (spec 0007). Claude Code oturum kayıtlarını okur; ağ ve yazma yok.
// Kurallar: docs/token-cost.md. Hata iletileri kayıt yolu ya da içerik taşımaz.
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

export class ReportError extends Error {}
const fail = (message) => { throw new ReportError(message) }

const REOPEN_MS = 60 * 60 * 1000
const WORK = new Set(['new-feature', 'analyze', 'plan', 'build', 'review', 'verify', 'change', 'fix-bug', 'refactor', 'upgrade'])
const STARTS_SPEC = new Set(['new-feature', 'analyze'])          // numarasızsa numarasını bekler
const DROPS = new Set([...STARTS_SPEC, 'change', 'fix-bug', 'refactor', 'upgrade'])

// --- okuma -----------------------------------------------------------------------------------

function readRecords(file, notes) {
  const lines = fs.readFileSync(file, 'utf8').split('\n')
  const last = lines.length - 1
  const records = []
  lines.forEach((line, i) => {
    if (line.trim() === '') return
    try { records.push(JSON.parse(line)) } catch {
      // Açık oturumun yarım kalmış son satırı bozuk kayıt değildir.
      if (i === last) notes.partial++
      else fail('kayıt bozuk: bir satır JSON olarak okunamadı')
    }
  })
  return records
}

function filesUnder(dir) {
  return fs.readdirSync(dir, { withFileTypes: true })
    .sort((a, b) => (a.name < b.name ? -1 : 1))
    .flatMap((e) => {
      const p = path.join(dir, e.name)
      if (e.isDirectory()) return filesUnder(p)
      return e.name.endsWith('.jsonl') ? [p] : []
    })
}

const norm = (p) => String(p).replaceAll('\\', '/').replace(/\/+$/, '').toLowerCase()
function belongs(records, roots) {
  if (roots.length === 0) return true
  const cwd = records.find((r) => r.cwd)?.cwd
  if (!cwd) return false
  const c = norm(cwd)
  return roots.map(norm).some((r) => c === r || c.startsWith(r + '/') || /^-\d{4}(\/|$)/.test(c.startsWith(r) ? c.slice(r.length) : ''))
}

function usageOf(message) {
  const u = message.usage
  if (!u) fail('beklenen alan yok: usage')
  for (const k of ['input_tokens', 'output_tokens', 'cache_creation_input_tokens', 'cache_read_input_tokens']) {
    if (typeof u[k] !== 'number') fail(`beklenen alan yok: usage.${k}`)
  }
  const w5 = u.cache_creation?.ephemeral_5m_input_tokens ?? 0
  const w1 = u.cache_creation?.ephemeral_1h_input_tokens ?? 0
  if (w5 + w1 !== u.cache_creation_input_tokens) fail('önbelleğe yazma toplamı 5 dk ve 1 saat ayrımıyla uyuşmuyor')
  return {
    input: u.input_tokens, write5m: w5, write1h: w1, read: u.cache_read_input_tokens, output: u.output_tokens,
    speed: u.speed ?? 'standard', geo: u.inference_geo || 'global',
  }
}

// Bir yanıt birden çok satırdır: anahtar message.id, dosya sırasındaki son kullanım sayılır.
function responsesOf(records, notes) {
  const byId = new Map()
  for (const r of records) {
    if (r.type !== 'assistant') continue
    if (r.message?.model === '<synthetic>') { notes.synthetic++; continue }
    const id = r.message?.id
    if (!id) fail('beklenen alan yok: message.id')
    let x = byId.get(id)
    if (!x) byId.set(id, x = { id, time: Date.parse(r.timestamp), branch: r.gitBranch, tools: [], spec: null })
    x.model = String(r.message.model).replace(/-\d{8}$/, '')
    x.usage = usageOf(r.message)
    for (const c of Array.isArray(r.message.content) ? r.message.content : []) if (c.type === 'tool_use') x.tools.push(c)
  }
  return byId
}

// --- spec'e bağlama --------------------------------------------------------------------------

const branchSpec = (b) => /^feature\/(\d{4})(?:-|$)/.exec(b ?? '')?.[1] ?? null
const textOf = (c) => (typeof c === 'string' ? c : (c ?? []).filter((x) => x.type === 'text').map((x) => x.text).join('\n'))

function commandOf(text) {
  const name = /<command-name>\/([\w-]+)<\/command-name>/.exec(text)?.[1]
  if (!name || !WORK.has(name)) return null
  const args = /<command-args>([\s\S]*?)<\/command-args>/.exec(text)?.[1] ?? ''
  return { name, spec: /^\s*(\d{4})(?=\s|$)/.exec(args)?.[1] ?? null }
}

// Heredoc gövdesi komut değil, yazılan metindir: atılır. git commit'e verilen ileti kalır; kapanışı
// olmayan << heredoc sayılmaz (aritmetik, aranan metin).
function withoutHeredocs(text) {
  const lines = text.split('\n')
  const message = /\bcommit\b[^\n]*?\s(?:-F|--file)[=\s]*["']?([^\s"';&|]+)/.exec(text)?.[1]
  const out = []
  for (let i = 0; i < lines.length; i++) {
    let line = lines[i]
    while (/\\$/.test(line) && i + 1 < lines.length) line = line.slice(0, -1) + lines[++i]
    out.push(line)
    const m = /(?<!<)<<(-?)\s*(["']?)([A-Za-z_]\w*)\2/.exec(line)
    if (!m) continue
    const end = lines.findIndex((l, k) => k > i && (m[1] ? l.replace(/^\t+/, '') : l).trimEnd() === m[3])
    if (end < 0) continue
    const target = />\s*["']?([^\s"'<>|;&]+)/.exec(line)?.[1]
    if (/\bgit\b.*\bcommit\b/.test(line)) out.push(...lines.slice(i + 1, end))
    else if (message && target === message) out.push('git commit ' + lines.slice(i + 1, end).join(' '))
    i = end
  }
  return out.join('\n')
}
// Betik yalnız komut konumundaysa çalıştırılmıştır; tırnak içinde aranan metin değildir.
const RUN = String.raw`(?:^|[\n;&|(])\s*(?:(?:(?:sh|bash)(?:\s+-[a-z]+)*|env|time|if|then|do|else|!|timeout\s+\S+|[A-Za-z_]\w*=(?:"[^"]*"|'[^']*'|[^\s"'$;&|()]*))\s+)*(?:[^\s"';&|()]*[\\/])?scripts[\\/]`
const GATE = new RegExp(RUN + String.raw`gate\s+(?:approve-spec|approve-plan|triage|ship)\s+(\d{4})\b`, 'g')
const SHIP = new RegExp(RUN + String.raw`gate\s+ship\s+(\d{4})\b`)
const NUMBER = new RegExp(RUN + String.raw`number\s+spec\b`)

export function toolSignals(tool) {
  const input = tool.input ?? {}
  const specs = []
  let ship = null
  let number = false
  if (/^(Edit|Write|MultiEdit)$/.test(tool.name)) {
    const m = /specs[\\/](?:active|plans)[\\/](\d{4})-/.exec(input.file_path ?? '')
    if (m) specs.push(m[1])
  }
  if (/^(Bash|PowerShell)$/.test(tool.name)) {
    const cmd = withoutHeredocs(String(input.command ?? ''))
    const found = []
    const add = (re) => { for (const m of cmd.matchAll(re)) found.push([m.index, m[1]]) }
    add(GATE)
    if (/\bgit\b[^\n]*\bcommit\b/.test(cmd)) {
      add(/\[plan (\d{4})\/[^\]\n]+\]/g)
      add(/\s--\s[^\n;&|]*?specs\/(?:active|plans)\/(\d{4})-/g)
    }
    add(/>\s*["']?[^\s"'<>|;&]*specs\/(?:active|plans)\/(\d{4})-/g)
    add(/\bsed\s+-i[^\n]*?\sspecs\/(?:active|plans)\/(\d{4})-/g)
    specs.push(...found.sort((a, b) => a[0] - b[0]).map((x) => x[1]))
    ship = SHIP.exec(cmd)?.[1] ?? null
    number = NUMBER.test(cmd)
  }
  return { specs, ship, number }
}

// Ana oturum: olaylar zaman sırasında yürünür, her yanıta spec (ya da null) yazılır.
export function attributeSession(records, responses) {
  if (responses.size === 0) return
  if (!records.some((r) => r.type === 'user' && r.origin?.kind === 'human')) {
    fail('beklenen alan yok: origin.kind (insan mesajı ayırt edilemiyor)')
  }
  const events = []
  const seen = new Set()
  const numberCalls = new Set()
  for (const r of records) {
    const time = Date.parse(r.timestamp)
    if (r.type === 'assistant' && responses.has(r.message?.id)) {
      if (!seen.has(r.message.id)) { seen.add(r.message.id); events.push({ time, response: responses.get(r.message.id) }) }
    } else if (r.type === 'user') {
      if (r.origin?.kind === 'human') events.push({ time, human: true, branch: r.gitBranch, command: commandOf(textOf(r.message?.content)) })
      else if (Array.isArray(r.message?.content)) {
        for (const c of r.message.content) if (c.type === 'tool_result') events.push({ time, result: c })
      }
    }
  }
  events.sort((a, b) => a.time - b.time)

  let current = null        // geçerli işaret
  let everSignalled = false // kural 6: dal yalnız ilk işarete kadar kullanılır
  let turn = []             // bu turun yanıtları
  let turnSignalled = false
  let blocked = false       // kural 5
  let waiting = null        // kural 4: numarasını bekleyen yanıtlar
  let shipped = null
  let lastBranch
  let lastResponse = null

  const signal = (spec) => {
    if (waiting) { for (const x of waiting) x.spec = spec; waiting = null }
    else if (!turnSignalled && !blocked && current !== spec) {
      // kural 2: önceki işaret yoksa tur başına kadar geri; farklıysa o yanıtlar bağlanamaz
      for (const x of turn) x.spec = current === null ? spec : null
    }
    current = spec
    everSignalled = true
    turnSignalled = true
    blocked = false
  }

  for (const e of events) {
    if (e.human) {
      if (shipped !== null && current === shipped) current = null
      shipped = null
      turn = []
      turnSignalled = false
      const reopened = lastResponse !== null && e.time - lastResponse > REOPEN_MS
      const b = branchSpec(e.branch)
      if (reopened) {
        if (current !== null && b !== null && b !== current) blocked = true
        lastBranch = e.branch   // ara verilmişken değişen dal işaret değildir
      }
      if (e.command) {
        if (e.command.spec) { waiting = null; signal(e.command.spec) }
        else if (DROPS.has(e.command.name)) {
          current = null
          everSignalled = true
          blocked = false
          waiting = STARTS_SPEC.has(e.command.name) ? [] : null
        }
      }
    } else if (e.result) {
      if (!numberCalls.has(e.result.tool_use_id)) continue
      const n = /(?:^|\s)(\d{4})\s*$/.exec(textOf(e.result.content))?.[1]
      if (n) signal(n)
    } else {
      const x = e.response
      const b = branchSpec(x.branch)
      if (lastBranch !== undefined && x.branch !== lastBranch && b !== null) signal(b)
      lastBranch = x.branch
      lastResponse = x.time
      const all = x.tools.map(toolSignals)
      x.tools.forEach((t, i) => { if (all[i].number) numberCalls.add(t.id) })
      const specs = all.flatMap((s) => s.specs)
      for (const s of specs) signal(s)
      const ship = all.map((s) => s.ship).filter(Boolean).at(-1)
      if (ship) shipped = ship
      if (new Set(specs).size > 1) x.spec = null           // tek yanıtta iki spec: kesin değil
      else if (blocked) x.spec = null
      else if (current !== null) x.spec = current
      else x.spec = everSignalled ? null : b
      if (waiting) waiting.push(x)
      turn.push(x)
    }
  }
}

function attributeAgents(agents, owner) {
  const pending = []
  for (const a of agents) {
    const prompt = textOf(a.records.find((r) => r.type === 'user')?.message?.content)
    const named = new Set([...prompt.matchAll(/specs[\\/](?:active|plans|done)[\\/](\d{4})-/g)].map((m) => m[1]))
    if (named.size === 1) setAgent(a, [...named][0], owner)
    else pending.push(a)
  }
  // Alt ajanı başlatan da alt ajan olabilir: sahibi belli olanlar bitene kadar dön.
  for (let moved = true; moved;) {
    moved = false
    for (const a of [...pending]) {
      const x = owner.get(a.toolUseId)
      if (!x || x.waitsForAgent) continue
      setAgent(a, x.spec, owner)
      pending.splice(pending.indexOf(a), 1)
      moved = true
    }
  }
  for (const a of pending) setAgent(a, null, owner)
}
function setAgent(a, spec) {
  for (const x of a.responses.values()) { x.spec = spec; x.waitsForAgent = false }
}

// --- toplama ---------------------------------------------------------------------------------

export function weigh(model, usage, rates) {
  let r = rates.models[model]
  if (!r) fail(`oranı bilinmeyen model: ${/^[\w.-]{1,60}$/.test(model) ? model : '(tanınmayan ad)'}`)
  const prompt = usage.input + usage.write5m + usage.write1h + usage.read
  if (r.over && prompt > r.over.promptTokens) r = r.over
  if (!['standard', 'fast'].includes(usage.speed)) fail('bilinmeyen hız değeri')
  if (!['global', 'us', 'not_available'].includes(usage.geo)) fail('bilinmeyen bölge değeri')
  const k = (usage.speed === 'fast' ? rates.fastMultiplier : 1) * (usage.geo === 'us' ? rates.usGeoMultiplier : 1)
    / rates.models[rates.base.model][rates.base.kind]
  return {
    input: usage.input * r.input * k,
    write: (usage.write5m * r.write5m + usage.write1h * r.write1h) * k,
    read: usage.read * r.read * k,
    output: usage.output * r.output * k,
  }
}

const emptyRow = () => ({ calls: 0, input: 0, write: 0, read: 0, output: 0, maxContext: 0, cost: { input: 0, write: 0, read: 0, output: 0 }, weighted: 0 })
function add(row, x, rates) {
  const u = x.usage
  const write = u.write5m + u.write1h
  row.calls++
  row.input += u.input; row.write += write; row.read += u.read; row.output += u.output
  row.maxContext = Math.max(row.maxContext, u.input + write + u.read)
  const w = weigh(x.model, u, rates)
  for (const k of Object.keys(w)) { row.cost[k] += w[k]; row.weighted += w[k] }
}

export function measure({ dirs, roots = [], rates }) {
  const notes = { folders: 0, sessions: 0, agents: 0, synthetic: 0, partial: 0 }
  const mains = []
  const agents = []
  for (const dir of dirs) {
    let files
    try { files = filesUnder(dir) } catch { fail('kayıt klasörü okunamadı') }
    const own = []
    for (const file of files) {
      const rel = path.relative(dir, file).split(path.sep)
      const isAgent = rel.includes('subagents')
      if (!isAgent && rel.length !== 1) continue
      let records
      try { records = readRecords(file, notes) } catch (e) { if (e instanceof ReportError) throw e; fail('kayıt dosyası okunamadı') }
      if (!belongs(records, roots)) continue
      const item = { records, responses: responsesOf(records, notes) }
      if (isAgent) {
        try { item.toolUseId = JSON.parse(fs.readFileSync(file.replace(/\.jsonl$/, '.meta.json'), 'utf8')).toolUseId } catch { /* eşleşme yok: bağlanamaz */ }
        for (const x of item.responses.values()) x.waitsForAgent = true
      }
      own.push([isAgent, item])
    }
    if (own.length) notes.folders++
    for (const [isAgent, item] of own) (isAgent ? agents : mains).push(item)
  }
  notes.sessions = mains.length
  notes.agents = agents.length

  for (const m of mains) attributeSession(m.records, m.responses)
  const owner = new Map()
  for (const f of [...mains, ...agents]) for (const x of f.responses.values()) for (const t of x.tools) if (t.id) owner.set(t.id, x)
  attributeAgents(agents, owner)

  const specs = new Map()
  const counted = new Set()
  for (const [kind, list] of [['main', mains], ['agent', agents]]) {
    for (const f of list) for (const x of f.responses.values()) {
      if (counted.has(x.id)) continue
      counted.add(x.id)
      const key = x.spec ?? 'none'
      let s = specs.get(key)
      if (!s) specs.set(key, s = { main: emptyRow(), agent: emptyRow(), total: emptyRow(), models: new Set(), from: Infinity, to: -Infinity })
      add(s[kind], x, rates)
      add(s.total, x, rates)
      s.models.add(x.model)
      s.from = Math.min(s.from, x.time); s.to = Math.max(s.to, x.time)
    }
  }
  if (counted.size === 0) fail('kayıt yok: ölçülecek yanıt bulunamadı')
  return { specs, notes }
}

// --- rapor -----------------------------------------------------------------------------------

const n = (x) => Math.round(x).toString().replace(/\B(?=(\d{3})+(?!\d))/g, '.')
const day = (t) => new Date(t).toISOString().slice(0, 10)

export function render({ specs, notes }, rates, wanted) {
  const keys = [...specs.keys()].filter((k) => k !== 'none').sort()
  if (wanted !== null && !specs.has(wanted)) fail(`spec ${wanted} için bağlanmış kullanım yok`)
  const shown = wanted === null ? keys : [wanted]
  const out = []
  const table = (rows) => {
    out.push('| | Çağrı | Girdi | Önbelleğe yazma | Önbellekten okuma | Çıktı | En büyük bağlam | Ağırlıklı maliyet |', '|---|---|---|---|---|---|---|---|')
    for (const [name, r] of rows) out.push(`| ${name} | ${n(r.calls)} | ${n(r.input)} | ${n(r.write)} | ${n(r.read)} | ${n(r.output)} | ${n(r.maxContext)} | ${n(r.weighted)} |`)
  }
  for (const k of shown) {
    const s = specs.get(k)
    out.push(`## Spec ${k}`, '', `Dönem: ${day(s.from)} – ${day(s.to)} (UTC) · Model: ${[...s.models].sort().join(', ')}`, '')
    table([['Ana oturumlar', s.main], ['Alt ajanlar', s.agent], ['**Toplam**', s.total]])
    const share = (key) => (s.total.weighted ? Math.round((100 * s.total.cost[key]) / s.total.weighted) : 0)
    out.push('', `Maliyetin payları: girdi %${share('input')} · yazma %${share('write')} · okuma %${share('read')} · çıktı %${share('output')}`, '')
  }
  const none = specs.get('none')
  out.push('## Bağlanamayan kullanım (bütün kayıtlar)', '')
  table([['Ana oturumlar', none?.main ?? emptyRow()], ['Alt ajanlar', none?.agent ?? emptyRow()], ['**Toplam**', none?.total ?? emptyRow()]])
  out.push('',
    `Ağırlıklı maliyet: her token türünün fiyatı, ${rates.base.model} girdi fiyatına oranlanır. Oranlar: ${rates.source}, ${rates.date}.`)
  for (const m of [...new Set([...shown, ...(none ? ['none'] : [])].flatMap((k) => [...specs.get(k).models]))].sort()) {
    const r = rates.models[m]
    const b = rates.models[rates.base.model][rates.base.kind]
    const f = (x) => String(+(x / b).toFixed(4)).replace('.', ',')
    out.push(`- ${m}: girdi ${f(r.input)} · yazma 5 dk ${f(r.write5m)} · yazma 1 saat ${f(r.write1h)} · okuma ${f(r.read)} · çıktı ${f(r.output)}`)
  }
  out.push('', `Okunan: ${notes.folders} klasör, ${notes.sessions} oturum, ${notes.agents} alt ajan. API çağrısı olmayan ${notes.synthetic} kayıt atlandı.`
    + (notes.partial ? ` Yarım kalmış ${notes.partial} son satır atlandı (açık oturum).` : ''),
  'Sınır: özetleme gibi yan çağrıların kullanımı kayıtlarda yoktur, bu sayılara girmez.')
  return out.join('\n') + '\n'
}

function main(argv) {
  const dirs = []
  const roots = []
  let wanted
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i]
    if (a === '--dir' && argv[i + 1]) dirs.push(argv[++i])
    else if (a === '--root' && argv[i + 1]) roots.push(argv[++i])
    else if (a === '--all' && wanted === undefined) wanted = null
    else if (/^\d{4}$/.test(a) && wanted === undefined) wanted = a
    else { process.stderr.write('usage: scripts/tokens <NNNN | --all>\n'); return 2 }
  }
  if (wanted === undefined) { process.stderr.write('usage: scripts/tokens <NNNN | --all>\n'); return 2 }
  try {
    if (dirs.length === 0) fail('kayıt yok: bu proje için oturum kaydı klasörü bulunamadı')
    const rates = JSON.parse(fs.readFileSync(new URL('./token-rates.json', import.meta.url), 'utf8'))
    process.stdout.write(render(measure({ dirs, roots, rates }), rates, wanted))
    return 0
  } catch (e) {
    process.stderr.write(`tokens: ${e instanceof ReportError ? e.message : 'beklenmeyen hata, rapor üretilmedi'}\n`)
    return 1
  }
}
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = main(process.argv.slice(2))
