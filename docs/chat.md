# Mesajlar (`Chat`)

Şirket içi yazışma: iki kişi arasında özel konuşma, proje ekibinin grup konuşması ve yapay zekâ asistanıyla konuşma.
Üst bardaki **Mesajlar** düğmesiyle sağda açılan panelde durur; sol menüde ve ayrı bir sayfası yoktur (Bölüm 6).
Durum: ekip onayı bekliyor.

## 1. Konuşma türleri

| Tür | Kodda | Kimler görür ve yazar | Asistan |
| --- | --- | --- | --- |
| Özel konuşma | `ConversationKind.Direct` | Yalnızca iki kişi. Aynı iki kişi arasında tek konuşma vardır (`DirectKey`) | Katılmaz |
| Proje grubu | `ConversationKind.Project` | Projede çalışanlar (`ProjectPeople.WorksOn`: atananlar, görev atananları, açık konu sorumluları). Üyelik hesaplanır: göreve atanan kişi gruba kendiliğinden girer, işi kalmayan çıkar. Proje başına tek konuşma | `@asistan` yazılınca cevap verir |
| Asistan konuşması | `ConversationKind.Assistant` | Yalnızca açan kişi. Bir kişinin birden fazla asistan konuşması olabilir; isteğe bağlı olarak bir projeye bağlanır | Her mesaja cevap verir |

- Proje grubu, projede çalışan biri ilk açtığında oluşur. Listede kişinin çalıştığı her proje görünür; henüz konuşması
  olmayanın `id`'si boştur.
- Proje grubuna ve projeye bağlı asistan konuşmasına yalnızca kayıt alan projede yazılır (`ProjectStatusRules.TakesRecords`);
  diğerlerinde okunur, yazınca 409 `ProjectAccess.NotWritableMessage`.
- Özel konuşma şirketin aktif bir kullanıcısıyla açılır; kişi kendisiyle konuşma açamaz. Pasife alınan kişiyle eski konuşma
  okunur, yeni mesaj yazılamaz.
- Mesaj düzenlenmez ve silinmez. Mesajlar proje verisi değildir: denetim kaydına yazılmaz.
- Başkasının konuşması 404 döner (var olduğu da söylenmez).

## 2. Asistan

Asistan, şirketin Bilgi Bankası'nı ve (konuşma bir projeye bağlıysa) projeyi bilir. Kayıt oluşturmaz; yalnızca cevap yazar.

- **Gönderilenler:** konuşmanın son 20 mesajı (yazanın adıyla), projeye bağlıysa projenin kodu, adı, açıklaması, durumu,
  aşamaları, görevleri (en fazla 60; kod, başlık, durum, öncelik, sorumlular, termin), açık riskleri ve açık konuları (en
  fazla 30'ar). Bilgi Bankası açıksa son mesaja en yakın belge parçaları servis tarafında bulunur.
- **Cevap:** `ChatMessage.AuthorKind = Assistant`, `SenderId` boş. Cevap Bilgi Bankası'na dayanıyorsa kullandığı belgelerin
  adları mesajın sonuna "Kaynak: …" olarak eklenir.
- **Kurallar:** diğer yardımcılarla aynı (`AgentGate`): şirketin iki anahtarı açık olmalı, aylık token sınırı dolmamış olmalı;
  yoksa 503 ve mesaj. Her cevap `AiUsage`'a `AiAssistant.Chat` olarak yazılır (proje grubu ve projeli konuşmada `ProjectId` ile).
- **Akış:** kişinin mesajı önce kaydedilir ve herkese iletilir. Ardından ekran `POST …/assistant-reply` çağırır. Asistan
  konuşmasında her mesajdan sonra çağrılır; proje grubunda yalnızca mesajda `@asistan` geçiyorsa (`ChatRules.MentionsAssistant`).
  Servis çağrılamazsa kişinin mesajı yine kayıtlıdır; ekran hatayı gösterir ve "Tekrar sor" sunar.
- Özel konuşmada asistan çağrılamaz (400).

## 3. Anlık iletim

SignalR hub'ı `/hubs/chat`. Tarayıcı token'ı `access_token` sorgu parametresiyle gönderir (WebSocket başlık taşıyamaz);
yalnızca `/hubs` altında okunur. Bağlanan her bağlantı `user-{userId}` grubuna girer. Hub'ın istemciden çağrılan metodu yoktur;
yazma her zaman API ile yapılır.

| Olay | Kime | İçerik |
| --- | --- | --- |
| `messageCreated` | Konuşmanın üyelerine (proje grubunda o anki üyelere), yazan da dahil | `ChatMessageDto` (`conversationId` ile) |

Bağlantı kopunca ekran yeniden bağlanır ve açık konuşmanın mesajlarını yeniden okur. Application katmanı hub'ı tanımaz:
`IChatNotifier` arayüzünü çağırır, API'deki `SignalRChatNotifier` iletir. İletim başarısız olursa mesaj yine kayıtlıdır.

## 4. API (`/api/v1/chat`)

| Uç nokta | Ne yapar |
| --- | --- |
| `GET /chat/conversations` | Kişinin konuşmaları: asistan, proje grupları (çalıştığı her proje), özel konuşmalar. Son mesaja göre sıralı, okunmamış sayısıyla |
| `GET /chat/unread-count` | Üst bardaki Mesajlar düğmesinin sayısı: bütün konuşmalardaki okunmamış mesajlar |
| `POST /chat/conversations/direct` `{ userId }` | O kişiyle özel konuşmayı açar ya da var olanı döner |
| `POST /chat/conversations/project` `{ projectId }` | Projenin grubunu açar ya da var olanı döner (projede çalışan olmak gerekir) |
| `POST /chat/conversations/assistant` `{ projectId? }` | Yeni asistan konuşması |
| `GET /chat/conversations/{id}` | Konuşmanın bilgisi: tür, başlık, proje, üyeler, yazılabilir mi, asistan açık mı |
| `GET /chat/conversations/{id}/messages?beforeId=` | En fazla 50 mesaj, eskiden yeniye; `hasMore` daha eskisi var mı |
| `POST /chat/conversations/{id}/messages` `{ text }` | Mesaj (en fazla 4000 karakter) |
| `POST /chat/conversations/{id}/assistant-reply` | Asistanın cevabı; kaydedilir ve iletilir |
| `POST /chat/conversations/{id}/read` | Konuşmayı son mesaja kadar okundu sayar |

Mesaj listesi `PageRequest` yerine `beforeId` alır: konuşma okunurken yeni mesaj gelir, sayfa numarası kayardı.

## 5. Veri

| Tablo | Alanlar |
| --- | --- |
| `Conversations` | `Kind`, `ProjectId` (grup ve projeli asistan konuşması), `DirectKey` (`"küçükId:büyükId"`, özel konuşmada; şirket içinde benzersiz), `Title` (asistan konuşmasında ilk mesajdan), `CreatedById`, `CreatedAt`, `LastMessageAt` |
| `ConversationMembers` | `ConversationId`, `UserId`, `LastReadMessageId`. Özel ve asistan konuşmasında üyeliği belirler; proje grubunda yalnızca okunma yerini tutar (üyelik hesaplanır) |
| `ChatMessages` | `ConversationId`, `AuthorKind` (`User`, `Assistant`), `SenderId` (asistanda boş), `Text` (en fazla 4000; asistan cevabı en fazla 8000), `CreatedAt` |

Hepsi `ITenantOwned`; hiçbiri silinmez ve denetim kaydına yazılmaz.

## 6. Ekran

- Üst barda, zilin yanında **Mesajlar** düğmesi: okunmamış mesaj sayısını gösterir, paneli açar ve kapatır. Panelin açık
  kalıp kalmadığı yalnızca o tarayıcıda hatırlanır.
- Panel her sayfanın sağında bir sütundur (320–380 px); sayfa daralır, üstüne binmez. Önce konuşma listesi (Asistan, Proje
  grupları, Kişiler; "+ Kişi", "+ Asistan"), bir konuşma seçilince o konuşma; "‹" listeye döner.
- Proje detayındaki **Ekiple konuş** paneli o projenin grubuyla açar (`ChatPanelService.openProject`).
- Panel kapalıyken gelen mesaj okunmuş sayılmaz; yalnızca düğmedeki sayı artar.
