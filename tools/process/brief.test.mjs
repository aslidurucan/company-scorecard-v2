import { test } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const SCRIPTS = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', '..', 'scripts')

// Geçici depo: gerçek scripts/check ve scripts/brief, sahte check.conf; ötekiler verilen çıktıyı basar.
function repo(t, { conf = [], fake = {} } = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'brief-'))
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }))
  fs.mkdirSync(path.join(dir, 'scripts'))
  for (const s of ['check', 'brief']) fs.copyFileSync(path.join(SCRIPTS, s), path.join(dir, 'scripts', s))
  fs.writeFileSync(path.join(dir, 'scripts', 'check.conf'), conf.join('\n') + '\n')
  for (const [name, { out, rc }] of Object.entries(fake)) {
    fs.writeFileSync(path.join(dir, 'scripts', name), `#!/bin/sh\ncat <<'END'\n${out}\nEND\nexit ${rc}\n`)
  }
  assert.equal(spawnSync('git', ['init', '-q', dir]).status, 0)
  const sh = (script, ...args) => {
    // İki akış, konuşmada göründüğü gibi tek sırada toplanır.
    const r = spawnSync('sh', ['-c', 'exec sh "$0" "$@" 2>&1', path.join(dir, 'scripts', script), ...args], { encoding: 'utf8', cwd: os.tmpdir() })
    return { rc: r.status, out: r.stdout }
  }
  return { dir, brief: (...a) => sh('brief', ...a), direct: (s, ...a) => sh(s, ...a) }
}
const logOf = (out) => /full output: (.+)$/m.exec(out)[1]
const noTimes = (s) => s.replace(/ \(\d+ s\)|, \d+ s(?=\))/g, '')
const lines = (s, re) => noTimes(s).split('\n').filter((l) => re.test(l))

function same(t, conf, ...args) {
  const r = repo(t, { conf })
  const direct = r.direct('check', ...args)
  const brief = r.brief('check', ...args)
  assert.equal(brief.rc, direct.rc, 'çıkış kodu aynı')
  assert.deepEqual(lines(brief.out, /^CHECK /), lines(direct.out, /^CHECK /), 'karar satırı aynı')
  const log = logOf(brief.out)
  assert.equal(noTimes(fs.readFileSync(log, 'utf8')), noTimes(direct.out), 'tam çıktı dosyada')
  assert.match(path.relative(r.dir, log), /^\.git[\\/]/, 'dosya commit edilemez')
  return brief
}

test('AC-8 yeşil: adım sonuçları ve karar gelir, adım çıktısı gelmez', (t) => {
  const b = same(t, ['requires one: true', 'one [fast]: echo UZUN-CIKTI', 'two: echo ikinci'])
  assert.equal(b.rc, 0)
  assert.deepEqual(lines(b.out, /./).slice(0, -1),
    ['ok    prerequisite: true (steps: one)', '<== one', '<== two', 'CHECK GREEN (full, 2 steps)'])
  assert.match(same(t, ['one [fast]: true', 'two: true'], '--fast').out, /^skip {2}two \(full only\)$/m)
})

test('AC-8 tek adım kırmızı: başarısız adımın hatası gelir, yeşil adımınki gelmez', (t) => {
  const b = same(t, ['one: echo YESIL-ADIM', 'two: for i in $(seq 1 100); do echo satir-$i; done; echo ASIL-HATA >&2; exit 7', 'three: echo KOSMAZ'])
  assert.equal(b.rc, 1)
  assert.match(b.out, /ASIL-HATA/)
  assert.match(b.out, /last 60 of 101 output line/)
  assert.match(b.out, /satir-42\n/)
  assert.doesNotMatch(b.out, /satir-41\n|YESIL-ADIM|KOSMAZ/)
})

test('AC-8 kırmızı adımın çıktısı brief\'in kendi satırlarına benzese de hata gelir', (t) => {
  // Adımın sahte CHECK satırı doğrudan çıktıda da vardır, bu yüzden same() yerine tek karar satırı aranır.
  const b = repo(t, { conf: ["one: echo ASIL-HATA; echo '==> alt adim'; echo '<== baska (1 s)'; echo 'skip  x'; echo 'CHECK GREEN (full, 1 steps)'; echo son; exit 1"] }).brief('check')
  assert.equal(b.rc, 1)
  assert.match(b.out, /last 6 of 6 output line/)
  assert.match(b.out, / ASIL-HATA\n/)
  assert.equal(lines(b.out, /^CHECK /).length, 1)
})

test('AC-8 residue içinde kırmızı adım: "note:" satırı hatayı düşürmez', (t) => {
  const out = ['==> run 1/2: ./scripts/check', '==> one', 'ASIL-HATA', 'note: derleyici notu', '<== one (1 s)', 'CHECK FAILED (full) at step: one',
    'RESIDUE TEST ABORTED (full): check failed in run 1'].join('\n')
  const b = repo(t, { fake: { residue: { out, rc: 1 } } }).brief('residue')
  assert.match(b.out, /ASIL-HATA[\s\S]*CHECK FAILED[\s\S]*RESIDUE TEST ABORTED/)
})

test('AC-8 satır sonu basmadan biten adım: yeşilde kısa kalır, kırmızıda metni gelir', (t) => {
  const green = same(t, ['one: echo GURULTU; printf sonsuz', 'two: true'])
  assert.doesNotMatch(green.out, /GURULTU|no verdict line/)
  assert.equal(lines(green.out, /^<== (one|two)/).length, 2)
  const red = same(t, ['one: echo ASIL; printf HATA-SONU; exit 1'])
  assert.match(red.out, / ASIL\n +HATA-SONU/)
})

test('AC-8 ön koşul eksik: neden ve ön koşulun çıktısı gelir, adım koşmaz', (t) => {
  const b = same(t, ['requires one: echo docker-kapali; false', 'one: echo KOSMAZ'])
  assert.equal(b.rc, 1)
  assert.match(b.out, /docker-kapali/)
  assert.match(b.out, /^CHECK FAILED \(full\) prerequisite not met: /m)
  assert.doesNotMatch(b.out, /KOSMAZ/)
})

const DOCTOR = ['== ANEW doctor ==', 'ok    core structure complete', 'ok    profile fast: runnable on this machine',
  'WARN  profile full: not runnable on this machine (steps: x) — environment gap, R-13', 'WARN  plan 0007 not approved', '== result: 0 fail, 2 warn =='].join('\n')

test('AC-8 doctor 0 ile bitti ama WARN var: uyarılar ve profiller gelir', (t) => {
  const b = repo(t, { fake: { doctor: { out: DOCTOR, rc: 0 } } }).brief('doctor')
  assert.equal(b.rc, 0)
  for (const s of ['WARN  plan 0007 not approved', 'WARN  profile full:', 'ok    profile fast:', '== result: 0 fail, 2 warn ==']) assert.ok(b.out.includes(s), s)
  assert.doesNotMatch(b.out, /core structure/)
})

test('AC-8 residue bulundu: karar ve kalan süreçler gelir, adım çıktısı gelmez', (t) => {
  const out = ['== residue test (full profile; settle 5s, memory tolerance 512 MB) ==', '==> run 1/2: ./scripts/check', '==> one', 'GURULTU', '<== one (3 s)',
    'CHECK GREEN (full, 1 steps, 3 s)', 'after run 1: 10 processes, 1 survivor(s), 0 not from check', '  survivor  42  node serve  (parent 1)', 'RESIDUE FOUND (full): stop what survived'].join('\n')
  const b = repo(t, { fake: { residue: { out, rc: 1 } } }).brief('residue')
  assert.equal(b.rc, 1)
  assert.match(b.out, /survivor {2}42/)
  assert.match(b.out, /^RESIDUE FOUND/m)
  assert.doesNotMatch(b.out, /GURULTU|no verdict/)
})

test('AC-8 selftest ve ci: FAIL ayrıntısı, doctor uyarısı ve adım özeti gelir', (t) => {
  const self = ['== scripts/check ==', 'ok    bir şey', 'FAIL  bozuk olan', '      | ayrinti', '== selftest: 1 passed, 1 failed =='].join('\n')
  const ci = ['== ci: doctor ==', DOCTOR, '== ci: selftest ==', self, '== ci: check ==', '==> one', 'KIRMIZI-NEDEN', '<== one (1 s)',
    'CHECK FAILED (full) at step: one', 'ci: doctor ok (1 s)', 'ci: selftest FAIL (2 s)', 'ci: check FAIL (3 s)', 'ci: FAIL — selftest check'].join('\n')
  const r = repo(t, { fake: { selftest: { out: self, rc: 1 }, ci: { out: ci, rc: 1 } } })
  for (const s of ['selftest', 'ci']) {
    const b = r.brief(s)
    assert.equal(b.rc, 1)
    assert.match(b.out, /^FAIL {2}bozuk olan\n {6}\| ayrinti$/m)
    assert.doesNotMatch(b.out, /bir şey|no verdict/)
  }
  const b = r.brief('ci').out
  for (const s of ['WARN  plan 0007 not approved', 'KIRMIZI-NEDEN', 'ci: check FAIL (3 s)', 'ci: FAIL — selftest check']) assert.ok(b.includes(s), s)
})

test('AC-8 tanınmayan biçim tam basılır; yanlış kullanım 2 döner; yalnız son 20 dosya kalır', (t) => {
  const r = repo(t, { fake: { doctor: { out: 'ok    yeni biçim\nbaşka satır', rc: 0 } } })
  const b = r.brief('doctor')
  assert.match(b.out, /no verdict line recognised/)
  assert.match(b.out, /ok {4}yeni biçim\nbaşka satır/)
  assert.equal(r.brief('gate').rc, 2)
  assert.equal(r.brief().rc, 2)
  const logs = path.dirname(logOf(b.out))
  for (let i = 0; i < 25; i++) { fs.writeFileSync(path.join(logs, `eski-${i}.log`), ''); fs.utimesSync(path.join(logs, `eski-${i}.log`), 1, i) }
  const last = logOf(r.brief('doctor').out)
  assert.equal(fs.readdirSync(logs).length, 20)
  assert.ok(fs.existsSync(last))
})
