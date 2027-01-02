# company-scorecard-v2

Built with ANEW v2.3.2 — the rules are in AGENTS.md.

## Yerelde çalıştırma
Makinede yalnız Docker gerekir; araç zinciri Docker imajlarıyla çalışır (`scripts/dk`).

```sh
cp .env.example .env                 # bir kez: AUTH_SIGNING_KEY ve SEED_PASSWORD doldurulur
docker compose up -d --build --wait   # web: http://127.0.0.1:8080 (WEB_PORT ile değişir)
docker compose down -v                # yığını ve veritabanı volume'unu kaldırır
```

`.env` değerleri `head -c 48 /dev/urandom | base64` ile üretilir. `AUTH_SIGNING_KEY` olmadan API açılmaz.
`SEED_PASSWORD` (en az 12 karakter) Development ortamında iki kurumu ve 8 kullanıcıyı yükler:
`sahip|satis|finans|goruntuleyici@boreas.test` ve `…@kuzey.test`; hepsinin parolası `SEED_PASSWORD`'dur.

Kontroller: `./scripts/check --fast` (derleme, birim, mimari, lint, tip, bileşen testleri) ve
`./scripts/check` (ek olarak entegrasyon, k6 smoke, bağımlılık denetimleri).

## Kurum açma (işletmeci)
Yeni bir kurumu yalnız işletmeci, sunucuda komutla açar (spec 0008, ADR-0005). API ayakta ve veritabanı güncel olmalıdır:

```sh
docker compose exec api dotnet Scorecard.Api.dll open-organization \
  --name "Boreas Mühendislik" --owner-name "Selim Boreas" --owner-email "selim@sirket.example"
docker compose exec api dotnet Scorecard.Api.dll renew-first-invitation --organization <kurum kimliği>
```

- İlk komut kurum kimliğini ve ilk Sahip'in davet bağlantısını yazar. Bağlantı 7 gün geçerlidir, bir kez kullanılır ve
  **bir daha gösterilmez**; kişiye siz iletirsiniz.
- **Kurum kimliğini saklayın.** İkinci komut (bağlantı kaybolduğunda ya da süresi dolduğunda, kurumun henüz kullanıcısı
  yokken) onu ister ve kimlik başka yerde gösterilmez.
- Ad ve e-posta kabuk geçmişinde, bağlantı terminalde kalabilir: iş bitince ikisini de temizleyin. Komut parola istemez.
- Bağlantının adresi `PUBLIC_URL`'dir (`.env`): kullanıcıların tarayıcıda açtığı site, `https://` ile. `http://` yalnız bu
  makine için kabul edilir. Boşsa yerel adres `http://127.0.0.1:<WEB_PORT>` kullanılır.
- Çıkış kodu: 0 yapıldı, 1 reddedildi ya da çalışamadı, 2 yanlış kullanım.

## Tek Sahip'in parolası (işletmeci)
Parolasını unutan kullanıcı için bağlantıyı kurumundaki bir Sahip ekrandan üretir (Ayarlar → Kullanıcılar). Kurumun tek
etkin Sahip'i parolasını unutursa işletmeci üretir (spec 0011, ADR-0007):

```sh
docker compose exec api dotnet Scorecard.Api.dll reset-owner-password --owner-email "selim@sirket.example"
```

- Bağlantı 24 saat geçerlidir, bir kez kullanılır, **bir daha gösterilmez** ve öncekini geçersiz kılar. Bağlantının adresi, kabuk
  geçmişi ve çıkış kodları yukarıdaki gibidir.
- **Önce isteyenin gerçekten o kişi olduğunu doğrulayın;** ürün bunu bilemez. Bağlantıyı alan, hesabı açar.
- Kurumda başka etkin Sahip varsa komut reddeder: bağlantıyı o Sahip üretir.
