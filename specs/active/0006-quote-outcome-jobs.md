# Spec 0006 — Teklif sonuçlandırma ve İş

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu bir teklifi sonuçlandırır: kazanıldı, kaybedildi ya da vazgeçildi. Teklif kazanılınca iş kendiliğinden açılır ve sözleşme tutarı aylara dağıtılır; kimse aynı veriyi ikinci kez girmez.
Şirket sahibi kazanma oranını ve kayıp nedenlerini, finans ise hangi ay ne kadar para beklendiğini görür.

Başarının ölçüsü:
- Kazanılan her teklifin tek bir işi ve toplamı sözleşme tutarına kuruşu kuruşuna eşit bir gelir planı vardır.
- Kaybedilen her teklifin bir kayıp nedeni vardır.
- Hiçbir kullanıcı başka kurumun işini, Satış başkasının teklifini göremez.

Bilinçli olarak yapılmayanlar: tahsilat işlenmez, Karne rakamları değişmez, açılan iş ve planı bu sürümde düzenlenemez.

## Requirements
1. **Sonuçlar ve geçişler.** Bir teklif üç sonuçtan biriyle kapanır:

   | Sonuç | Geçilebilen durumlar |
   |---|---|
   | KAZANILDI | GÖNDERİLDİ |
   | KAYBEDİLDİ | GÖNDERİLDİ, REVİZYONDA |
   | VAZGEÇİLDİ | TASLAK, GÖNDERİLDİ, REVİZYONDA |

   - Diğer her geçiş reddedilir ve teklif değişmez. Kapanan teklif geri açılamaz, düzenlenemez, gönderilemez, revize edilemez.
   - Sözleşme tutarı müşteriye gönderilmiş son sürümden gelir; bu yüzden REVİZYONDA teklif önce gönderildi olarak işaretlenir ve ekran bunu söyler.
   - Süresi dolmuş teklif de kapatılabilir. Kazanılırken ekran geçerliliğin dolduğunu söyler ama engellemez.
   - Bu tablo BR-2'yi netleştirir; `docs/domain.md`'ye bu spec'le yazılır.
2. **Kim sonuçlandırır.** Sahip kurumun her teklifini, Satış yalnız sorumlusu olduğu teklifi sonuçlandırır. Finans ve Görüntüleyici sonuçlandıramaz.
   - İşi açmak kazanmanın sonucudur; ayrı bir yetki değildir. Yetki matrisi değişmez. Satış açılan işi değiştiremez.
3. **Kayıp ve vazgeçme.** Kayıp nedeni zorunludur: fiyat, rakip, zamanlama ya da diğer (BR-4). İki sonuçta da isteğe bağlı bir not yazılabilir: en çok 500 karakter, baştaki ve sondaki boşluklar atılır.
4. **Kazanma.** Kullanıcı dağıtımı seçer ve oluşacak gelir planını kaydetmeden önce görür. Kaydedince teklif KAZANILDI olur, iş ve gelir planı açılır.
   - Teklif, iş, gelir planı ve olay kaydı birlikte yazılır; biri olmazsa hiçbiri olmaz (BR-6).
   - Bir teklif en çok bir iş açar: çift tıklama, aynı anda gelen iki istek ya da yanıtı kaybolan bir isteğin tekrarı ikinci iş açmaz.
5. **Dağıtım.** Üç seçenek vardır:
   - *Tek seferlik:* tutarın tamamı seçilen ayda.
   - *Eşit taksit:* seçilen aydan başlayan 2–60 ardışık ay. Taksit, tutar bölü sayının en yakın kuruşa yuvarlanmışıdır (yarım kuruş yukarı); fark son taksite eklenir (BR-9). 480.000 ₺ ÷ 7 = altı kez 68.571,43 ve son taksit 68.571,42.
   - *Elle:* 1–60 satır; her satırda bir ay ve bir tutar. Bir ay yalnız bir kez geçer, aylar atlanabilir. Tutarların yazımı ve sınırları teklif tutarıyla aynıdır (spec 0004, Req 1). Seçilince o an görünen planın satırlarıyla başlar.
   - İlk ay, içinde bulunulan ay ile 24 ay sonrası arasındadır. Son ay, ilk aydan en çok 59 ay sonradır.
   - Her satır en az 0,01 ₺'dir. Bölünemeyecek kadar küçük tutar için ekran daha az taksit ister.
   - Satırların toplamı sözleşme tutarına tam eşittir. Elle dağıtımda tutmuyorsa kayıt reddedilir; ekran farkı ve yönünü (eksik ya da fazla) yazar.
   - Hatalı alan kaydedilmez, hatanın yanında ne yapılacağı yazar, girilenler korunur.
6. **İş.** İş, `İŞ-NNN` numarası alır: kurum içinde 001'den sıralıdır, yıl dönünce sıfırlanmaz, 999'dan sonra dört haneyle sürer, tekrar etmez ve değişmez.
   - Başlık, müşteri ve sorumlu tekliften gelir. Sözleşme tutarı teklifin son sürümünün tutarıdır. Durumu AKTİF'tir.
   - Gelir planı satırları BEKLİYOR durumunda başlar.
7. **İşler ve Gelir ekranı.** Sahip, Satış ve Finans kurumun bütün işlerini okur; Görüntüleyici erişemez.
   - Liste: başlık, numara, müşteri, sözleşme tutarı, dağıtım, durum, sorumlu. En yeni açılan önce; bir seferde 50 iş gelir, "Daha fazla göster" sonrakileri ekler.
   - Ayrıntı: iş bilgisi (durum, sözleşme tutarı, açılış günü, ilk ay, dağıtım), kaynak teklif ve toplamıyla gelir planı. Her işin kendi adresi vardır.
   - Satış, sorumlusu olmadığı işin sorumlu adını ve kaynak teklifini görmez; diğer her şeyini görür. Böylece spec 0004'ün "başkasının teklifi görünmez" kuralı iş üzerinden delinmez.
   - Başka kurumun işi, var olmayan iş ve bozuk kimlik aynı "bulunamadı" yanıtını alır (spec 0003, Req 4). Yetkisiz ve "bulunamadı" denemeleri olay kaydına yazılır.
8. **Kapanan teklifler listede.** Durum filtresi varsayılan olarak "Tüm açık teklifler"dir. "Sonuçlananlar", "Kazanıldı", "Kaybedildi" ve "Vazgeçildi" seçenekleri eklenir.
   - Bunlardan biri seçiliyken "Sonuçlandığı dönem" filtresi çıkar: içinde bulunulan çeyrek (varsayılan), önceki yedi çeyrek ya da tümü.
   - Kapananlar en son sonuçlanan önce sıralanır, yaşları "—" yazar, "Süresi doldu" etiketi almazlar. Kazanılanın durumunda iş numarası da yazar.
   - Ayrıntıda sonuçlanma günü, varsa kayıp nedeni ve not görünür. Kazanılan teklif işine bağlantı verir.
   - Kapanan teklif açık hattın toplamından ve sayısından çıkar.
   - Görünürlük kuralı aynıdır: Satış yalnız kendi kapanan tekliflerini görür.
9. **Kazanma oranı.** Teklif Hattı başlığının altında, içinde bulunulan takvim çeyreğinde sonuçlanan teklifler için kazanılan ve kaybedilen sayısı ile oran yazar (BR-5).
   - Oran adet ve son sürüm tutarı bazında ayrı hesaplanır, en yakın tam yüzdeye yuvarlanır (yarım yukarı). VAZGEÇİLDİ girmez.
   - Kazanılan ve kaybedilen yoksa oranlar "—" yazar.
   - Satış yalnız kendi tekliflerinin, Sahip ve Finans kurumun oranını görür. Filtreler oranı değiştirmez.
10. **Zaman.** Sonuçlanma günü, çeyrek ve "içinde bulunulan ay" sunucu saatiyle ve Europe/Istanbul'a göre belirlenir.
11. **Eşzamanlı değişiklik.** Teklifin eski haline dayanan sonuçlandırma reddedilir, hiçbir şey yazmaz ve spec 0004'teki "Teklif bu arada değişti" uyarısını gösterir.
12. **İz.** Sonuçlandırma (eski ve yeni durum, kayıpta neden kodu) ve iş açılışı (iş ve teklif kimliği) olay kaydına yazılır: zaman, kurum, kullanıcı ile. Unvan, başlık, not ve tutar kayda girmez.
13. **Para.** Gösterim ve kesinlik spec 0004, Req 13 ile aynıdır. Planı, farkı, toplamı ve oranı sunucu hesaplar; ekran yalnız gösterir.

## User experience
- **Flow:**
  - Gönderilmiş teklif seçilir → "Sonuçlandır" altında "Kazanıldı" → dağıtım sayfası, plan önizlemesi → "Kazanıldı olarak kapat ve işi aç" → açılan işin ayrıntısı.
  - "Kaybedildi" → neden ve not → "Kaybedildi olarak kapat". "Vazgeçildi" → not → "Vazgeçildi olarak kapat". İkisinde de ayrıntı kapanmış haliyle kalır, liste tazelenir.
  - Menüde "İşler ve Gelir" → liste → iş ayrıntısı → kaynak teklif.
- **States (Teklif Hattı'na eklenenler):**
  - *sonuç düğmeleri:* TASLAK: Vazgeçildi · GÖNDERİLDİ: Kazanıldı, Kaybedildi, Vazgeçildi · REVİZYONDA: Kaybedildi, Vazgeçildi ve "Kazanıldı demek için önce son sürümü gönderildi olarak işaretleyin." Finans düğme görmez.
  - *kayıp formu, vazgeçme formu:* "Bu sonuç geri alınamaz." yazar; "Geri dön" formu kapatır.
  - *neden seçilmedi:* "Bir kayıp nedeni seçin."
  - *kaydediliyor:* düğme kapalıdır. *kaydedilemedi:* "Sonuç kaydedilemedi. Seçimleriniz duruyor; birazdan tekrar deneyin."
  - *çakışma:* spec 0004'teki uyarı.
  - *sonuçlananlar listesi, kazanılan seçili, kaybedilen seçili.*
  - *açık teklif yok:* kapanan teklif varken "Açık teklif yok." ve "Sonuçlananları göster"; filtreler durur. "Henüz teklif yok" yalnız hiç teklif yokken çıkar.
  - *filtre sonucu boş:* "Bu filtreye uyan teklif yok." ve "Filtreyi temizle".
- **States (dağıtım sayfası):**
  - *tek seferlik, eşit taksit (açılış: 2 taksit, bu ay), elle.*
  - *toplam tutmuyor:* fark ve yönü. *hatalı alanlar.*
  - *süresi dolmuş:* uyarı, düğme açık kalır.
  - *yükleniyor, kaydediliyor;* *kaydedilemedi:* "İş açılamadı. Seçimleriniz duruyor; birazdan tekrar deneyin." *çakışma;* yeniden yüklenince dağıtım seçimi korunur, tutar yenilenir.
  - *kazanılamaz:* teklif GÖNDERİLDİ değilse "Bu teklif kazanıldı olarak kapatılamaz." ve teklife bağlantı.
  - *bulunamadı, yetki yok:* spec 0004'teki gibi.
- **States (İşler ve Gelir):** *liste, yükleniyor, hata* ("İşler yüklenemedi", "Tekrar dene"), *boş* ("Henüz iş yok", "Bir teklif kazanıldığında işi burada açılır."), *ayrıntı, bulunamadı* ("İş bulunamadı"), *yetki yok.*
- **Design reference:** Claude artifact "Şirket Karnesi" mockup tuvali, https://claude.ai/artifact/3YhB4UpwjPm4GNucdTN9mP, sürüm `1798350032-fee4` (2026-12-27).
  Artboard'lar: "Teklif Hattı — sonuçlandırma (spec 0006)", "Teklif kazanıldı — gelir planı (spec 0006)", "İşler ve Gelir — liste ve ayrıntı (spec 0006)". Tweaks › role ve state durumları gösterir. Kaynak: brief, Ekran 2 ve 3. Mockup ile bu metin ayrışırsa metin geçerlidir.
- **Accessibility:**
  - Bütün akış klavyeyle yapılır. Her alanın etiketi vardır, elle dağıtımın satır alanları ve "Sil" düğmeleri satırıyla adlandırılır.
  - Hata metni alana bağlıdır, odak ilk hatalı alana gider. Kaydetme hatası, çakışma ve toplam farkı duyurulur. Form açılınca ve kapanınca odak kaybolmaz.
  - Tabloların açıklaması ve sütun başlıkları vardır. Durum yalnız renkle anlatılmaz.
  - Dokunma hedefleri en az 44 px, kontrast en az 4.5:1. 390 px genişlikte sayfa yatay kaymaz; tablolar kendi kutusunda kayar.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu; Kimlik doğrulama ve RBAC; Para hesapları — `docs/domain.md`, Sensitive areas 1, 2 ve 5. Plan onayı ve triage insandadır; hiçbir kriter ship'te başka spec'e taşınamaz.
- Ölçek: kurum başına yılda 2.000 teklif, 10 kullanıcı. Teklif Hattı önbelleğe alınmaz.
- Split: proposed (iki dilim): 0006 → bu spec + "Tahsilat ve iş yönetimi" (sonraki spec); bu dilim kept as one — aslidurucan, 2026-12-27. Gerekçe: BR-6 teklifin kapanmasını ve işin açılmasını tek işlemde ister; plansız açılan işler sonradan elle tamamlanmak zorunda kalırdı.
- Supersedes: spec 0004'ün "boş" durumu (artık yalnız hiç teklif yokken) ve "Bu filtreye uyan açık teklif yok." metni. Spec 0004'ün diğer davranışları aynen kalır.
- Kapsam dışı:
  - Tahsilat, kısmi tahsilat, GECİKTİ görünümü ve gecikme günü (BR-11): dönemi geçen satır sonraki spec'e kadar BEKLİYOR görünür.
  - İşi tamamlama ya da iptal etme, plan düzenleme, teklifsiz iş (BR-7). Yanlışlıkla kazanılan teklifin işi sonraki spec'e kadar iptal edilemez.
  - Süresiz aylık sözleşme. Aylık bitişli sözleşme eşit taksitle karşılanır.
  - Kayıp nedenleri raporu, geçmiş çeyreklerin oranı, mali yıla göre çeyrek, Karne kartları, public onay.

## Acceptance criteria
- [ ] AC-1 — Geçişler: Requirement 1 tablosundaki altı geçiş çalışır; altı durumun diğer bütün sonuçlandırma denemeleri reddedilir ve teklif değişmez. Kapanan teklifte düzenleme, gönderme ve revizyon da reddedilir.
- [ ] AC-2 — Kayıp ve vazgeçme: nedensiz ya da bilinmeyen nedenli kayıp ve 501 karakter not reddedilir; dört neden ve 500 karakter not kabul edilir. Vazgeçme notsuz kapanır.
- [ ] AC-3 — Kazanma: teklif KAZANILDI olur; başlık, müşteri, sorumlu ve sözleşme tutarı tekliften (R1 varsa R1'den) gelen tek bir AKTİF iş ve BEKLİYOR satırları açılır. Kullanıcı işin ayrıntısına gider.
- [ ] AC-4 — Bütünlük: teklif, iş, plan ve olay kaydından herhangi biri yazılamazsa hiçbiri yazılmaz. Çift tıklama, aynı anda gelen 10 istek ve başarılı isteğin tekrarı tek iş bırakır.
- [ ] AC-5 — Eşit taksit: 480.000 ÷ 7 Requirement 5'teki satırları verir. 2 ve 60 kabul, 1 ve 61 reddedilir. 0,01 ile 999.999.999,99 arasındaki örneklerde ve bütün taksit sayılarında ya toplam sözleşme tutarına tam eşit ve her satır en az 0,01'dir ya da istek reddedilir.
- [ ] AC-6 — Elle ve tek seferlik: toplamı 1 kuruş eksik ya da fazla plan reddedilir, fark ve yönü yazar. Boş plan, 61 satır, tekrar eden ay, 0, eksi ve `1250.50` tutar reddedilir. Ay atlayan geçerli plan ve tek seferlik kabul edilir.
- [ ] AC-7 — Aylar: ilk ay olarak geçen ay ve 25 ay sonrası reddedilir, bu ay ve 24 ay sonrası kabul edilir. Son ay ilk aydan 59 ay sonra kabul, 60 ay sonra reddedilir. "Bu ay" Europe/Istanbul gece yarısının iki yanında sahte saatle doğrulanır.
- [ ] AC-8 — Önizleme: ekranda görülen plan, kaydedilen planla satır satır aynıdır.
- [ ] AC-9 — İş numarası: kurumun ilk işi İŞ-001'dir, iki kurumun sayaçları ayrıdır, yıl dönünce sürer, aynı anda kazanılan 10 teklif 10 farklı numara alır.
- [ ] AC-10 — Kurum sınırı: başka kurumun işi ve kapanan teklifi listede, oranda ve filtrelerde görünmez. Kimliğiyle okuma, önizleme ve sonuçlandırma, var olmayan kayıtla bire bir aynı 404 yanıtını alır.
- [ ] AC-11 — Rol ve sahiplik: dört rolün sonuçlandırma, önizleme ve iş okuma işlemleri Requirement 2 ve 7 ile bire bir aynıdır.
  - Satış başkasının teklifini kapatamaz ve önizleyemez (404); Finans kapatamaz (403); Görüntüleyici her istekte 403 alır.
  - Satış başkasının işini görür, ama yanıtta sorumlu adı ve kaynak teklif bulunmaz.
  - Yetki matrisi değişmez. Ret ve "bulunamadı" denemeleri olay kaydına düşer.
- [ ] AC-12 — Liste: durum ve dönem filtreleri Requirement 8'deki gibi çalışır, sorumlu filtresiyle birlikte uygulanır. Çeyreğin ilk ve son anında (Europe/Istanbul) kapanan teklif doğru çeyrekte görünür. Kapanan teklif açık toplamdan ve sayıdan çıkar.
- [ ] AC-13 — Kazanma oranı: adet ve tutar bazında doğrudur, vazgeçilenler ve önceki çeyrek girmez, sonuç yokken "—" yazar, yalnız kayıp varken %0 yazar. Yarım yüzde yukarı yuvarlanır. Satış yalnız kendi oranını görür; filtre oranı değiştirmez.
- [ ] AC-14 — Eşzamanlılık: teklifin eski haline dayanan sonuçlandırma reddedilir, iş açmaz, hiçbir şey yazmaz ve çakışma uyarısı çıkar; "Güncel hali yükle" son hali getirir ve dağıtım seçimini korur.
- [ ] AC-15 — İz: sonuçlandırma ve iş açılışı olay kaydında Requirement 12'deki alanlarla bulunur; unvan, başlık, not ve tutar bulunmaz.
- [ ] AC-16 — İşler ekranı: liste ve ayrıntı Requirement 7'deki alanlarla ve sırayla görünür; 51 işte 50'si görünür, "Daha fazla göster" 51.'yi ekler. İş adresi doğrudan açılır. Menüde "İşler ve Gelir" bağlantıdır.
- [ ] AC-17 — Ekran durumları: User experience'taki her durum metinleri ve düğmeleriyle görünür.
- [ ] AC-18 — Erişilebilirlik: üç sonuç ve elle dağıtım yalnız klavyeyle tamamlanır; odak ilk hatalı alana gider ve kaybolmaz; hata, çakışma ve toplam farkı duyurulur; 390 px genişlikte sayfa yatay kaymaz.
- [ ] AC-19 — `./scripts/check` (fast + full) bu makinede ve CI'da yeşildir; her test adımı sıfırdan fazla test koşturur; residue temizdir (fast + full).

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (onaydan sonra) |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | 10 / 4 / 5 (review 1–4 ve VERIFY 1–2; ertelenenler B-17 ve B-18) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | ship anında bilinmiyor (üretim yok) |
