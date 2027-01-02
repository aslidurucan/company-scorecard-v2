# ADR 0007 — Parola yenileme üçüncü oturumsuz yüzeydir; yalnız bekleyen bağlantı saklanır; Redis commit'ten önce, kilit en son silinir

- Status: Accepted (aslidurucan, 2027-01-02)
- Date: 2027-01-02

## Context
Spec 0011 ile parolasını unutan kişi, Sahip'in ya da işletmecinin ürettiği bağlantıyla giriş yapmadan yeni parola belirler.
Bu, davet ve public tekliften sonra üçüncü oturumsuz yüzeydir ve var olan bir hesabı açar. Parola değişince eski parola,
açık oturumlar ve hesap kilidi birlikte bitmelidir; bunların bir kısmı veritabanında, bir kısmı Redis'tedir. Aynı anda eski
parolayla giriş, tazeleme, rol değişikliği, devre dışı bırakma ya da yeni bağlantı üretme sürüyor olabilir.

## Decision
- **Oturumsuz yüzey iki istekle sınırlıdır:** `PreviewPasswordResetQuery`, `CompletePasswordResetCommand`. Bağlantı davetinki
  gibidir (ADR-0005): 256 bit, veritabanında yalnız SHA-256 özeti, adreste `#`'ten sonra, sunucuya istek gövdesinde. IP sayacı
  davetinkinden ayrıdır.
- **Tabloda yalnız bekleyen bağlantı durur,** kişi başına bir satır. Kullanma ve iptal satırı siler; yenisi yeni kimlikle
  eklenir. Geçersizliğin nedeni bu yüzden hiçbir yanıttan anlaşılmaz.
- **Kilit sırası uzar:** kullanıcı → oturum → davet → bağlantı (ADR-0006). Üretme, kullanma, rol ve erişim değişikliği önce
  etkilenen kullanıcıyı `FOR NO KEY UPDATE` ile kilitler, bağlantıyı ondan sonra okur. Kullanma, oturumlardan önce yalnız
  aynı kişinin bağlantısını kilitler; o kişinin oturumlarını kilitleyen herkes önce aynı kullanıcı satırını bekler.
- **Giriş, denetlediği parolanın hâlâ geçerli olduğunu kilit altında doğrular:** özet değişmişse hatalı parola gibi reddeder.
- **Redis commit'ten önce silinir:** önce oturum işaretleri, en son hesap kilidi ve sayaçları. Biri silinemezse işlem geri
  alınır, yanıt 503'tür ve bağlantı yeniden denenebilir.
- **Tek Sahip'in bağlantısını işletmeci komutu üretir** (`reset-owner-password`). Hiçbir uç bu işi çağırmaz (mimari test).

## Consequences
- Eski parolayla açılmış ya da yenilemeyle yarışan hiçbir oturum açık kalmaz.
- Redis silinip commit başarısız olursa kişi çıkmış, hesap kilidi kalkmış olur ama eski parola geçerli kalır. Kazanılan en çok
  bir kilit süresidir ve geçerli bağlantı ister.
- Bağlantıyı üreten Sahip onu kendisi kullanabilir; üretim ve kullanım olay kaydından görülür (spec 0011, kabul edilen risk).
- Kullanılmış bağlantının bilgisi kalmaz: yanıtı alamayan kişi sayfayı yenilerse "geçersiz bağlantı" görür.

## Alternatives considered
- **Davet tablosunu kullanmak:** aynı desen, ama davet henüz kullanıcı olmayan kişiyi, bu kayıt var olan hesabı anlatır;
  iptal kuralları ve tekillikleri farklıdır.
- **Redis'i commit'ten sonra silmek:** Redis yoksa parola değişmiş, eski oturum açık kalmış olurdu.
- **Girişte parolayı kilit altında denetlemek:** yarışı kapatırdı, ama satırı parola özeti hesaplanırken kilitli tutardı.

## Revisit triggers
- E-posta gönderimi geldiğinde: kişi bağlantıyı kendisi isteyebilir.
- İkinci doğrulama adımı eklendiğinde.
