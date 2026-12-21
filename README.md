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
