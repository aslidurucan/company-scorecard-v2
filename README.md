# company-scorecard-v2

Built with ANEW v2.3.2 — the rules are in AGENTS.md.

## Yerelde çalıştırma
Makinede yalnız Docker gerekir; araç zinciri Docker imajlarıyla çalışır (`scripts/dk`).

```sh
docker compose up -d --build --wait   # web: http://127.0.0.1:8080 (WEB_PORT ile değişir)
docker compose down -v                # yığını ve veritabanı volume'unu kaldırır
```

Kontroller: `./scripts/check --fast` (derleme, birim, mimari, lint, tip, bileşen testleri) ve
`./scripts/check` (ek olarak entegrasyon, k6 smoke, bağımlılık denetimleri).
