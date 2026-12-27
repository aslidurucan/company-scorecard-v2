# Token maliyeti

Spec 0007'nin ölçümü: ne sayılır, nasıl bağlanır, referans nedir. Komut: `./scripts/tokens NNNN`
(`docs/commands.md`). Kod: `tools/process/`.

## Ne sayılır
- Kaynak, Claude Code'un bu makinedeki oturum kayıtlarıdır; projenin bütün worktree'leri okunur.
- Bir model yanıtı kayıtta birden çok satırdır. `message.id` başına bir kez, dosyadaki son kullanım değeriyle sayılır.
- **Ağırlıklı maliyet:** her token türünün yayımlanmış fiyatı, Opus 5.6 girdi fiyatına oranlanır ve toplanır. Birimi "Opus 5.6 girdi token'ı"dır, para değildir. Oranlar, kaynağı ve tarihi `tools/process/token-rates.json` içindedir.
- Karşılaştırılan iki spec aynı oranlarla ölçülür. Oranlar değişirse referans da yeniden ölçülür; kayıtları silinmişse eski oranlar kullanılır.

## Kullanım spec'e nasıl bağlanır
Tur, insanın yazdığı mesajla başlar (`origin.kind` = `human`). İşaretler: segment komutundaki NNNN,
`scripts/gate … NNNN`, `scripts/number spec` çıktısı, `[plan NNNN/…]` commit'i, `specs/active|plans/NNNN`
dosyasına yazma, `feature/NNNN` dalına geçiş. Okumak ve metinde geçmek işaret değildir.

1. Son işaret geçerlidir, daldan üstündür ve yenisi gelene kadar sürer.
2. Turun ilk işareti, önceki işaret yoksa tur başına kadar geri uygulanır. Önceki işaret farklıysa o turun ilk işarete kadarki yanıtları bağlanamaz.
3. İşaret düşer: ship edilen spec için ship turunun sonunda; numarasız `/new-feature`, `/analyze`, `/change`, `/fix-bug`, `/refactor` ve `/upgrade` komutunda.
4. Numarasız `/new-feature` ya da `/analyze` ile başlayan yanıtlar oturumdaki ilk spec işaretine bağlanır. Araya başka bir iş komutu girerse ya da işaret gelmezse bağlanamaz.
5. 60 dakikadan uzun aradan sonra `feature/NNNN` dalı eski işaretle çelişiyorsa, yeni işarete kadar bağlanamaz; geri uygulanmaz.
6. Henüz hiç işaret yoksa `feature/NNNN` dalı kullanılır, o da yoksa bağlanamaz.
7. Alt ajan, görev metnindeki tek spec dosyasına bağlanır; yoksa ya da birden çoksa onu başlatan yanıtın spec'ine.

Kural 3–5, kural 1 ve 2'nin istisnasıdır. Bağlanamayan kullanım ayrı satırdadır, dağıtılmaz.

## Bilinen sınırlar
- Özetleme gibi yan çağrıların kullanımı kayıtlarda yoktur. 0004'ün tamamını ve 0006'nın çoğunu içeren oturumda Claude Code'un kendi toplamı ölçülenden %8,9 fazladır (2026-12-27).
- Ship turundan sonraki işler (birleştirme, CI bekleme) bağlanamayan satırına yazılır.
- Claude Code eski kayıtları siler; ölçüm ship'te yapılıp yazılmalıdır.
- Komut, kabuk ayrıştırıcısıyla değil desenle okunur: tırnak içinde `|`, `;` ya da yeni satırdan sonra gelen `scripts/gate … NNNN` metni işaret sayılabilir.
- Kayıt biçimi belgelenmiş bir sözleşme değildir. Beklenen alan yoksa araç hata verir, sıfır yazmaz.

## Referans — 2026-12-27
Süreç değişmeden önce ölçüldü. İki spec'in de kayıtları eksiksizdir; yukarıdaki sınırlar ikisi için de geçerlidir.
Oranlar (platform.claude.com, 2026-12-27; Opus 5.6): girdi 1 · yazma 5 dk 1,25 · yazma 1 saat 2 · okuma 0,05 · çıktı 5.

### Spec 0004

Dönem: 2026-12-25 – 2026-12-26 (UTC) · Model: claude-opus-5-6

| | Çağrı | Girdi | Önbelleğe yazma | Önbellekten okuma | Çıktı | En büyük bağlam | Ağırlıklı maliyet |
|---|---|---|---|---|---|---|---|
| Ana oturumlar | 135 | 320 | 1.195.404 | 25.158.898 | 288.499 | 360.186 | 5.091.568 |
| Alt ajanlar | 82 | 178 | 2.959.056 | 14.840.601 | 175.638 | 354.312 | 5.319.218 |
| **Toplam** | 217 | 498 | 4.154.460 | 39.999.499 | 464.137 | 360.186 | 10.410.786 |

Maliyetin payları: girdi %0 · yazma %58 · okuma %19 · çıktı %22

### Spec 0006

Dönem: 2026-12-27 – 2026-12-27 (UTC) · Model: claude-opus-5-6

| | Çağrı | Girdi | Önbelleğe yazma | Önbellekten okuma | Çıktı | En büyük bağlam | Ağırlıklı maliyet |
|---|---|---|---|---|---|---|---|
| Ana oturumlar | 185 | 446 | 1.539.784 | 41.190.615 | 369.342 | 366.966 | 6.986.255 |
| Alt ajanlar | 76 | 162 | 1.612.608 | 10.196.302 | 177.294 | 332.507 | 3.412.207 |
| **Toplam** | 261 | 608 | 3.152.392 | 51.386.917 | 546.636 | 366.966 | 10.398.462 |

Maliyetin payları: girdi %0 · yazma %49 · okuma %25 · çıktı %26

| Kalite ölçüsü | 0004 | 0006 |
|---|---|---|
| Düzeltme turu | 3 | 3 |
| Bilinen gerileme | 0 | 0 |
| Kaçan hata | ship anında bilinmiyor (üretim yok) | ship anında bilinmiyor (üretim yok) |

**Karşılaştırmada spec 0006 kullanılır.** Sıradaki spec (B-16, tahsilat ve iş yönetimi) onun devamıdır: aynı modül,
hem alan kuralı hem ekran içerir, para hesabı vardır. 0004 ilk teklif modülünü kurduğu için kapsamı farklıdır.
Hedef: en az %40 düşüş, yani ağırlıklı maliyet 6.239.077 ya da altı; kalite ölçüleri kötüleşmeden.

## Eski kural → yeni yer (spec 0007, AC-7)
Yalnız metni değişen kurallar; listede olmayan her kural yerinde ve aynıdır. `AGENTS.md` hiç değişmedi.

| Eski kural | Eski yer | Yeni yer | Fark |
|---|---|---|---|
| Analist `AGENTS.md`, `docs/domain.md`, mimari sınırları ve spec şablonunu okur | `docs/roles/analyst.md` | `workflows/reading.md` ANALYZE | aynı dosyalar, bölümleriyle |
| Geliştirici spec'i, planı, check çıktısını, `AGENTS.md`'yi ve bütün `docs/`'u okur | `docs/roles/developer.md` | aynı yer + `workflows/reading.md` PLAN, BUILD | "bütün `docs/`" yerine liste; gerisi gerekince |
| Plan `docs/` altından architecture, conventions, testing, security'ye dayanır | `prompts/plan.md` | aynı yer + PLAN listesi | dördü de listede; testing bölümleriyle |
| İnceleyici conventions, security, architecture okur; üreticinin oturumunu okumaz | `docs/roles/reviewer.md` | aynı yer + REVIEW listesi | architecture bölümleriyle; yasak aynen |
| QA'nın okudukları; üreticinin sohbetini okumaz | `docs/roles/qa.md` | aynı yer + VERIFY listesi | ekleme |
| Check çıktısı konuşmada gösterilir, dosyaya kaydedilmez | `prompts/build.md` | aynı yer; `docs/testing.md`, Evidence policy 2 | gösterilen: `scripts/brief` sonucu. Tam çıktı `.git` altında, depoya giremez, kanıt değildir |
| Karar satırları plana SHA ile yazılır | `prompts/build.md` | aynı yer | aynı |
| Commit'i yalnız check'in kendi çıkış kodu geçirir; çıktı sonra gösterilir | `docs/git.md`, Commits | aynı yer | örnek komut `./scripts/brief check && …`; çıkış kodu check'inkidir |
| İnceleyici check koşabilir, hiçbir dosya yazamaz | `prompts/review.md` | aynı yer | aynı; check'i kısa çıktıyla koşması önerilir |
| İnceleme rapor tamamlanınca biter; düzeltmeden sonra yalnız düzeltme diff'i incelenir | `prompts/review.md`; `workflows/feature-development.md`, 8 | aynı yer | Critical hemen bildirilir; bu yüzden incelenmeyen bölüm sonraki turda tam incelenir, bitmeden VERIFY başlamaz; yalnız belge değiştiren tur da buna uyar |
| Lite'ta `/new-feature` işi tek oturumda taşıyabilir | `docs/roles/README.md`, Session rules 1 ve 6 | aynı yer; `workflows/segments.md`, The chainer | insan kapısından sonra devir; insan isterse aynı oturum |
| QA çıktıyı konuşmada gösterir, dosya yazmaz | `prompts/verify.md` | aynı yer | check ve ci, brief ile gösterilir |
| CI koşarken REVIEW başlayabilir; TRIAGE yeşili bekler; kırmızı BUILD'e döner | `prompts/build.md` | aynı yer; `workflows/segments.md`, Joined waits | "başlayabilir" → zincirde "birlikte başlar"; tek segment yine devirde durur; bekleme ve dönüş aynen; inceleme başladıktan sonraki BUILD commit'leri de triage'dan önce incelenir |
| Yalnız gerçek bulgu, bulgu başına en küçük değişiklik | `prompts/build.md`, §fixes | aynı yer | ek: aynı hata türü değişen ekranlarda aranır |
| Düzeltme diff'i, tam yeşilden sonra incelemeye ya da VERIFY'a gider | `prompts/build.md`, §fixes | aynı yer; `workflows/segments.md`, Joined waits | zincirde yeniden inceleme CI ile birlikte başlar, TRIAGE yeşili bekler; doğrudan VERIFY'a giden tur yeşili bekler |
| BUILD, REVIEW, TRIAGE ve SHIP adımları | `workflows/feature-development.md`, 5, 6, 7, 10 | aynı satırlar | yalnız ekleme |
| Kapı başına tek karar; onayla devam | `/new-feature`, beş kopya | aynı yer | ek: karar yazılınca yeni oturuma devir |

## ANEW'den ayrılan dosyalar
`/upgrade` bunları `merge` diye listeler; spec 0007'nin eklemeleri korunur.
- `workflows/`: `segments.md`, `feature-development.md`, `README.md`
- `prompts/`: `build.md`, `plan.md`, `review.md`, `verify.md`
- `docs/`: `roles/` altında dört kart ve `README.md`, `testing.md`, `git.md`, `commands.md`
- `specs/TEMPLATE.md`, `specs/TEMPLATE-mini.md`
- `/new-feature`: `.claude/commands/` ve `adapters/` altında dört kopya

Yalnız projeye ait, ANEW'de karşılığı yok: `scripts/tokens`, `scripts/brief`, `tools/process/`,
`workflows/reading.md`, bu dosya ve `scripts/check.conf` içindeki `process-tools` adımı.
