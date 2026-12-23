# Davet e-postası ve "Parolamı unuttum"

Yeni kullanıcı ve yeni şirketin ilk yöneticisi e-postayla davet edilir; kişi gelen bağlantıyla kendi parolasını belirler.
Aynı bağlantı "Parolamı unuttum" için de kullanılır. Geçici parola yolu kalır: e-posta kurulu değilse ya da kişinin gerçek
adresi yoksa kullanılır. İlk Platform Yöneticisi yine yapılandırmayla açılır ([multi-tenancy.md](multi-tenancy.md) → 6).

## 1. Akış

1. Şirket Yöneticisi kullanıcıyı ekler (ya da Platform Yöneticisi şirketi açar), geçici parola vermez.
2. Kullanıcı `IsInvitationPending = true` ile kaydedilir. Parolası kimsenin bilmediği rastgele bir değerdir: boş bırakılsaydı
   geliştirme ortamında açılış seed'i ona test parolasını yazardı.
3. E-posta gider: `{App:PublicUrl}/set-password#<anahtar>`.
4. Kişi parolasını belirler, giriş ekranına döner ve giriş yapar. Bağlantı e-postaya geldiği için adres de doğrulanmış olur.

## 2. Bağlantı kuralları (`PasswordLinkRules`)

| Kural | Değer |
| --- | --- |
| Anahtar | 256 bit rastgele; veritabanında yalnızca SHA-256 özeti (`User.PasswordLinkHash`) |
| Süre | Davet 7 gün, yeni parola 1 saat |
| Kullanım | Bir kez. Parola her değiştiğinde (`User.ReplacePassword`) silinir; açık oturumlar da kapanır |
| Kişi başına | Tek bağlantı; yenisi eskisini geçersiz kılar |
| "Parolamı unuttum" | Kişi başına 2 dakikada bir e-posta |

- Anahtar adreste `#` işaretinden sonradır ve API'ye istek gövdesinde gönderilir; sunucu loglarına düşmez.
- Bağlantının adresi `App:PublicUrl`'den kurulur, isteğin `Host` başlığından değil (başlığı isteği gönderen seçer).
- Pasif kullanıcının ya da pasif şirketin kullanıcısının bağlantısı çalışmaz.
- `.local`, `.localhost`, `.test`, `.example`, `.invalid` ile biten adreslere e-posta gönderilmez (seed kullanıcıları `@isdlc.local`).

## 3. Uç noktalar

| İstek | Kim | Cevap |
| --- | --- | --- |
| `GET /auth/options` | Herkes | `200` `{ emailEnabled }`; kapalıyken ekranlar daveti ve "Parolamı unuttum"u göstermez |
| `POST /auth/forgot-password` `{ email }` | Herkes | Her zaman `204`; adresin kayıtlı olup olmadığı söylenmez, e-posta cevaptan sonra gönderilir |
| `POST /auth/password-link` `{ token }` | Herkes | `200` `{ fullName, email, isInvitation, companyName }`; bağlantıyı tüketmez |
| `POST /auth/set-password` `{ token, newPassword }` | Herkes | `204`; kişi ardından giriş yapar |
| `POST /users`, `POST /tenants` | Yönetici | `temporaryPassword` gönderilmezse davet. Cevapta `invitationSent`: `false` ise kayıt açıldı ama e-posta gitmedi |
| `POST /users/{id}/send-password-link` | Şirket Yöneticisi | `204`; davet bekliyorsa daveti yeniler, değilse yeni parola bağlantısı gönderir. Gönderilemezse `503` |

| Mesaj | Ne zaman |
| --- | --- |
| "Bağlantı geçersiz ya da süresi dolmuş. Yeni bir bağlantı isteyin." | Kullanılmış, süresi dolmuş, bilinmeyen ya da pasif kullanıcının bağlantısı (`400`) |
| "E-posta gönderimi kurulu değil; geçici parola verin." | E-posta kapalıyken davet (`400`) |
| "Bu adrese e-posta gönderilemez; geçici parola verin." | Gerçek olmayan adres (`400`) |
| "E-posta gönderilemedi. Biraz sonra tekrar deneyin." | Posta sunucusu kabul etmedi (`503`; nedeni logda) |

## 4. E-posta gönderimi

`IEmailSender` → `SmtpEmailSender` (MailKit). Ayarlar `Email` bölümünde: `Host`, `Port`, `UserName`, `Password`, `FromAddress`
(boşsa `UserName`), `FromName`. Varsayılan sunucu Gmail'dir (`smtp.gmail.com:587`). Başka bir servise geçmek yalnızca ayar
değişikliğidir. `UserName`, `Password` ya da `App:PublicUrl` boşsa e-posta kapalıdır.

- Hesap ve parola repoya yazılmaz: lokalde `dotnet user-secrets` (README → E-posta), canlıda ortam değişkeni.
- Gmail'de hesabın kendi parolası değil, **uygulama şifresi** kullanılır.
- Bağlantı her zaman TLS iledir; `UseTls: false` yalnızca aynı bilgisayardaki bir posta sunucusu içindir.
- Loga adres ve e-postanın içeriği yazılmaz.
