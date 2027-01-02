# ADR 0006 — Rol ve erişim değişikliği satır kilitleriyle sıralanır; oturum işareti commit'ten önce kurulur ve silinir

- Status: Accepted (aslidurucan, 2027-01-02)
- Date: 2027-01-02
- Extended by: `0007-password-reset-surface.md` (kilit sırasına parola yenileme bağlantısı eklenir, 2027-01-02)

## Context
Spec 0009 ile Sahip bir kullanıcının rolünü değiştirir ya da erişimini kapatır ve kullanıcının bütün oturumları o anda
kapanır. Aynı anda giriş, tazeleme, davet oluşturma ya da başka bir Sahip'in işlemi sürüyor olabilir. Hiçbiri eski rolle
açık oturum, sahipsiz davet ya da Sahip'siz kurum bırakmamalıdır. Oturumun açık olduğunu iki yer söyler: veritabanı ve
Redis'teki işaret (ADR-0003). İkisi tek işlemde yazılamaz; Redis'e ulaşılamadığında "kaydedildi" de denmemelidir.

ADR-0003'te giriş, işareti commit'ten sonra kuruyordu. Araya giren bir kapatma işaretin silinmesinden sonra onu yeniden
kurdurabilir ve kapatılmış oturumu 15 dakika açık bırakabilirdi.

## Decision
- **Kilit sırası her yerde kullanıcı → oturum → davettir;** iki kullanıcı satırı kimlik sırasıyla kilitlenir.
- **Değiştiren kilitler:** yapanın ve etkilenenin satırı `FOR NO KEY UPDATE`. Yapanın etkin Sahip olduğu token'dan değil,
  kilitli satırdan denetlenir; değilse 401. Karşılıklı iki düşürmeden yalnız biri bu denetimi geçer.
- **Dayanan tutar:** giriş kullanıcıyı, davet oluşturma ve yenileme yapanı `FOR SHARE` ile yeniden okur ve commit'e kadar
  tutar. Değişiklik ya onlardan önce commit edilir ve görülür, ya da onları bekler ve yazdıklarını kapatır.
- **İşaret commit'ten önce, satır kilidi altında kurulur** (giriş: kullanıcı; tazeleme: oturum).
- **Rol ve erişim değişikliği işaretleri commit'ten önce, en son adımda siler.** Silme başarısızsa işlem geri alınır ve yanıt
  503'tür. Silinenler kullanıcının süresi dolmamış bütün oturumlarıdır; önceden iptal edilmiş olanlar da içindedir.
- Çıkış ve tekrar kullanım ADR-0003'teki gibi kalır: orada iptal kesinleşmeden oturum kapandı denmez ve silme sondadır.

## Consequences
- Kapatılan bir oturumun geri açıldığı ya da eski rolle yeni oturum açıldığı bir sıra yoktur.
- İşaretler silinip commit başarısız olursa kullanıcı çıkmış olur ama rolü değişmez. Oturum tazelemeyle geri gelir; yanıt 503'tür.
- İşaret kurulup girişin commit'i başarısız olursa işaret boşa kalır: kimseye o oturumun token'ı verilmemiştir.
- Kilit, parola doğrulanırken değil yalnız oturum açılırken tutulur. Redis yavaşsa o kullanıcının satırı en çok Redis
  zaman aşımı kadar bekler; başka kullanıcılar etkilenmez.
- Bu sırayı bozan yeni bir kod derleyiciden geçer. Kilitleri `UserConcurrencyTests`, işaretin commit'ten önce kurulup
  silinmesini `UserRedisDownTests` sınar.

## Alternatives considered
- **Her istekte rol ve durumu veritabanından okumak:** yarış kalmazdı, ama her isteğe bir sorgu ekler ve ADR-0003'ü bozar.
- **İşaretleri commit'ten sonra silmek:** Redis yoksa rol değişmiş, oturum açık kalmış olur ve "kaydedildi" yanlış olurdu.
- **Yalnız sürüm denetimi (kilitsiz):** karşılıklı düşürmede iki farklı satır değişir; sürüm çakışmaz ve Sahip kalmayabilir.
- **Serializable işlem:** aynı korumayı verir, ama çakışmada yeniden deneme ister ve Redis'in sırasını yine kurmaz.

## Revisit triggers
- Oturum deposu Redis dışına taşındığında ya da rol başka bir kaynaktan (SSO) geldiğinde.
- Kullanıcı satırında kilit beklemesi ölçülür hale geldiğinde.
