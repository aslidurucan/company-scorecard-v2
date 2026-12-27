import { test } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import path from 'node:path'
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
    assert.ok(section(read(m[1]), m[2].trim() === 'Forbidden dependencies' ? 'Forbidden dependencies (make them testable)' : m[2].trim()), `${m[1]} § ${m[2]}`)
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
