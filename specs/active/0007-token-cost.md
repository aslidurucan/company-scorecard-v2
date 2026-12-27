# Spec 0007 — Geliştirme sürecinin token maliyeti

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Self-critique: done

## Intent
Projeyi geliştiren kişi, bir spec'i bugünkü kaliteyle ama daha düşük token maliyetiyle bitirmek ister.
2026-12-27 ölçümünde bağlam okumasının %83'ü iki uzun ana oturumdan geldi; ikisi de yaklaşık 366 bin token'a ulaştı. Bu yüzden önce oturumlar kısalır, sonra gereksiz okuma ve büyük çıktılar azalır.

Başarının ölçüsü:
- Benzer büyüklükteki bir sonraki spec'in ağırlıklı maliyeti, referans spec'e göre en az %40 düşer.
- Düzeltme turu, gerileme ve kaçan hata sayısı artmaz.

Bilinçli olarak yapılmayanlar: uygulama değişmez, daha ucuz model ya da düşük efor denenmez, hiçbir kapı, inceleme ya da test kaldırılmaz.

## Requirements
1. **Ölçüm.** Geliştirici tek komutla bir spec'in token kullanımını görür.
   - Rapor; ana oturumları ve alt ajanları ayrı gösterir: çağrı sayısı, girdi, önbelleğe yazma, önbellekten okuma, çıktı, en büyük bağlam ve ağırlıklı maliyet.
   - Ağırlıklı maliyet, token türlerini yayımlanmış fiyat oranlarıyla birleştiren tek sayıdır. Oranlar, kaynağı ve tarihi raporda yazar. Karşılaştırılan iki spec aynı oranlarla hesaplanır.
   - Her model yanıtı bir kez ve son kullanım değeriyle sayılır.
   - Kullanım oturuma göre değil, yanıt yanıt spec'e bağlanır. Hangi spec'e ait olduğu kesin olmayan yanıt, bağlanamayan kullanım satırına yazılır.
   - Bir spec'e bağlanamayan kullanım ayrı bir satırda gösterilir; sessizce atılmaz ya da dağıtılmaz.
   - Kayıt yoksa ya da okunamıyorsa rapor bunu söyler ve hata ile biter; sıfır maliyet göstermez.
2. **Gizlilik.** Rapor yalnız sayı, tarih, model adı ve spec numarası içerir. Konuşma metni, dosya içeriği ve kişisel bilgi içermez. Ölçüm makinede yapılır, hiçbir yere gönderilmez.
3. **Referans.** Süreç değişmeden önce spec 0004 ve 0006 ölçülür, sonuçları depoda tarihiyle saklanır. Karşılaştırmada kapsamı yeni spec'e yakın olan kullanılır; seçim ve gerekçesi yazılır.
4. **Kısa oturumlar.** `/new-feature` lite modda her insan kapısında durur ve kararı dosyaya yazdıktan sonra işi yeni oturuma devreder.
   - Devir mesajı, yeni oturumda yazılacak tek komutu verir. Yeni oturum yalnız dosyalardan doğru adımı bulur; önceki konuşma gerekmez.
   - `Approvals: auto` ile geçilen kapılarda insan beklenmez, ek durak oluşmaz.
   - Kullanıcı aynı oturumda sürdürmek isterse sürdürebilir.
5. **Gerekli okuma.** Her segmentin başlangıçta okuyacağı dosyalar tek yerde listelenir. Bunların dışındaki belgeler yalnız işin gerektirdiği bölümüyle okunur.
   - Kurallar kısaltılırken hiçbir kural kaybolmaz ve anlamı değişmez. `AGENTS.md`'deki sekiz değişmez kural kelimesi kelimesine kalır.
6. **Kısa çıktılar.** Yeşil bir doğrulama konuşmaya adım sonuçlarını ve son kararı getirir. Kırmızı bir doğrulama ayrıca başarısız adımın hatasını getirir. Tam çıktı her iki durumda dosyada kalır ve yeri yazılır.
   - Doğrulamanın kapsamı, çıkış kodu ve kanıt satırları değişmez.
7. **Kalite korumaları.** İnsan kapıları, bağımsız inceleme, hassas alan kuralları, tam `check` ve korunan testler aynen kalır. Token tasarrufu bir adımı atlamanın gerekçesi olamaz; bu, süreç kurallarında yazar.
8. **Sonucun izlenmesi.** Bundan sonra her spec'in ship kaydında ağırlıklı maliyeti yazar. İlk benzer spec'te sonuç referansla karşılaştırılır; %40 hedefi tutmazsa ya da kalite ölçülerinden biri kötüleşirse nedeni ve öneri insana sunulur.
9. **Hatayı erken yakalamak.** Ekranı değişen bir spec'te BUILD, incelemeye geçmeden önce değişen akışları gerçek tarayıcıda dener.
   - Deneme, spec'in o akış için saydığı hata yanıtlarını (kaydedilemedi, çakışma, bulunamadı, yetki yok) ve yalnız klavye kullanımını kapsar. Odağın her yanıttan sonra nerede olduğu yazılır.
   - Sonuç bir çalışma kontrolüdür, kanıt değildir. Bağımsız inceleme ve VERIFY aynen yapılır.
   - Gerçek bir bulgu düzeltilirken aynı hata türü değişen ekranların tamamında aranır. Onaylı kapsamın dışında kalanlar düzeltilmez, triage'da insana sunulur.
   - Gerekçe: spec 0006'daki 10 gerçek bulgunun 5'i klavye odağıydı ve üç düzeltme turunun üçünde de vardı.
10. **Beklemeleri birleştirmek.** Aynı kararı bekleten işler (CI'ın tam koşusu ve bağımsız inceleme gibi) birlikte başlatılır. Hepsi bitince sonuçları tek mesajda, tek karar olarak sunulur.
   - Kırmızı bir CI, Critical bir bulgu ya da insanın yapması gereken bir iş beklemeden bildirilir.
   - Triage yine CI'ın tam yeşilini bekler; hiçbir sonuç özetlenirken atlanmaz.

## User experience
none — no user interface

## Constraints & out of scope
- Sensitive area: none. Uygulama kodu, veri ve yetkiler değişmez.
- Uygulama sırası: BUILD, spec 0006 ship edildikten sonra başlar.
- Araç zinciri kuralı geçerlidir: makinede Docker dışında yeni bir kurulum gerekmez.
- Süreç dosyaları ANEW'den gelir. Yapılan değişiklikler `/upgrade` sırasında ayırt edilebilir ve korunabilir olmalıdır.
- %40 hedefi bu spec'in kabul kriteri değildir: ancak sonraki bir spec bittiğinde ölçülebilir (Requirement 8).
- Hedef bir öneridir, ölçümden türetilmedi. Benzer iki spec arasındaki fark kesin bir deney değildir.
- Kapsam dışı: model ve efor seçimi, canlı maliyet uyarısı ya da bütçe sınırı, para birimi cinsinden fatura, uygulamaya LLM özelliği, strict modun oturum düzeni.

## Acceptance criteria
- [x] AC-1 — Ölçüm: bilinen değerli örnek kayıtlarda rapor, Requirement 1'deki alanları ve ağırlıklı maliyeti elle hesaplanan değerlerle aynı verir. Tekrarlanan yanıt kaydı bir kez, son değeriyle sayılır.
- [x] AC-2 — Bağlama ve eksik veri: iki spec'in çalışıldığı ve dalın çalışılan spec'ten farklı olduğu örnek kayıtlarda her yanıt doğru spec'e ya da bağlanamayan kullanım satırına yazılır. Kayıt yokken, bozukken ya da spec numarası bilinmezken rapor nedeni yazar, sıfırdan farklı çıkış koduyla biter.
- [x] AC-3 — Gizlilik: örnek kayda konan işaretli konuşma metni, dosya yolu ve e-posta raporda bulunmaz. Ölçüm ağ erişimi olmadan çalışır.
- [x] AC-4 — Referans: spec 0004 ve 0006'nın ölçümü, oranları ve tarihiyle süreç değişikliğinden önceki bir commit'te bulunur. Verisi eksik olan spec eksik diye işaretlidir.
- [x] AC-5 — Devir: lite zincirinin her insan kapısı için, yalnız dosyaları gören yeni bir oturum devir komutuyla doğru sonraki adımı söyler. `auto` kapılarında ek durak yoktur.
- [x] AC-6 — Okuma listesi: her segmentin başlangıç okuması tek yerde listelidir ve listedeki her dosya vardır. Listelerin toplam boyutu öncesi ve sonrasıyla raporlanır; hiçbir segmentte artmaz.
- [x] AC-7 — Kural kaybı yok: değişen süreç dosyalarındaki her eski kural için yeni yeri gösteren bir eşleme vardır ve bağımsız inceleme bunu doğrular. Sekiz değişmez kuralın metni aynıdır.
- [x] AC-8 — Çıktı: yeşil, tek adımı kırmızı ve ön koşulu eksik koşularda konuşmaya gelen metin Requirement 6'ya uyar. Çıkış kodları ve `CHECK GREEN` satırı önceki davranışla aynıdır, tam çıktı dosyadadır.
- [x] AC-9 — İzleme: spec şablonunun ship tablosunda ağırlıklı maliyet satırı vardır. Sonraki benzer spec'te yapılacak karşılaştırma `specs/backlog.md`'de kayıtlıdır.
- [x] AC-11 — Erken yakalama: BUILD kuralı, Requirement 9'daki denemeyi ve aynı hata türünü arama adımını içerir. Ekranı değişmeyen bir spec'te bu adım istenmez. Kural, denemenin inceleme ve VERIFY yerine geçmediğini yazar.
- [x] AC-12 — Beklemeler: REVIEW ve TRIAGE kuralları Requirement 10'u içerir. Örnek bir turda CI ve inceleme bitince tek triage mesajı çıkar; kırmızı CI ve Critical bulgu örneklerinde bildirim hemen gelir.
- [x] AC-10 — `./scripts/check` (full) ve `./scripts/ci doctor selftest` yeşildir; uygulama kodunda değişiklik yoktur.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (Requirement 9 ve 10, AC-11 ve AC-12; aslidurucan, 2026-12-27) |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 13 / 0 / 6 (review 1–3 ve VERIFY 1–2; ertelenenler B-20 ve B-21) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
| Weighted token cost (`./scripts/tokens NNNN`) | 5.505.426 (ship anında; birleştirme sonrası hariç. Ekransız süreç işi olduğu için 0006 ile karşılaştırılmaz, B-19) |
