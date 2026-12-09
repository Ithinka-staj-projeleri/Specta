# Bilgi Bankası

Şirketin belgelerine soru sorulan sayfa (`/knowledge-base`, modül `KnowledgeBase`). Şirket yöneticisi belge yükler;
şirketteki herkes soru sorar. Cevap yalnızca şirketin belgelerinden yazılır ve dayandığı bölümler gösterilir. Hiçbir
cevap kaydedilmez.

**Durum:** PLANNING.md'de "sonraki sürüm" olarak duruyordu (Yapay Zekâ Merkezi, Bilgi Bankası). Ekip onayı bekliyor.

## Nasıl çalışır

```
Yükleme (Şirket Yöneticisi)
  dosya ──► backend: DocumentText ile metin ──► IFileStorage'a dosya, KnowledgeDocuments'a kayıt
                         │
                         └─► ai/: metni ~600 karakterlik bölümlere ayırır ──► lokal embedding modeli ──► Qdrant
                                                                                (bu makinede)          (şirket etiketiyle)

Soru (herkes)
  soru ──► backend ──► ai/: soruyu vektöre çevirir ──► Qdrant'ta şirketin en yakın 6 bölümü (benzerlik ≥ 0,45)
                                                         │
                                  hiçbiri yoksa ◄────────┤  "bulunamadı" (model çağrılmaz, token harcanmaz)
                                                         └─► bölümler + soru maskelenir ──► şirketin metin modeli
  cevap + kaynaklar ◄── backend: kaldırılmış belgelerin bölümlerini atar ◄── cevap ve kullandığı bölüm numaraları
```

- **Belgeler backend'dedir.** Kayıt `KnowledgeDocuments` tablosunda, dosya `IFileStorage`'da (`{şirket}/knowledge/{rastgele}.uzantı`).
- **Arama dizini yapay zekâ servisindedir.** Qdrant ayrı bir vektör veritabanıdır (docker-compose'da `qdrant`, `ai` profiliyle
  açılır). Yalnızca `ai/` servisi kullanır; dizin kaybolursa belgeler "Yeniden işle" ile tekrar dizine eklenir.
- **Şirket ayrımı:** Her bölüm şirketinin kimliğiyle (`tenant_id`) saklanır. Arama ve silme her zaman bu kimliğe göre
  süzülür. Kimliği backend, giriş yapan kullanıcının şirketinden verir; istek gövdesinden okunmaz.
- **Ne dışarı çıkar:** Belge işlenirken metin bu makineden çıkmaz (lokal model). Soru sorulunca yalnızca bulunan birkaç
  bölüm ve soru, diğer yardımcılardaki gibi maskelenip şirketin metin modeline gider.

## Embedding modeli

Varsayılan `BAAI/bge-m3` (FlagEmbedding ile torch, CPU; ~2,3 GB, ilk kullanımda indirilir, Docker'da `isdlc-ai-models`
volume'ünde kalır). Depodaki ONNX kopyası ve görseller indirilmez. `KNOWLEDGE_EMBEDDING_MODEL` ile değiştirilir; başka bir
ad fastembed ile çalışır (ONNX). Model değişince belgeler yeniden işlenmelidir (her model kendi Qdrant koleksiyonunu
kullanır) ve eşik o modele göre yeniden ayarlanır.

**Karar (9 Aralık 2026, Erva):** Daha büyük model olduğu için (568M parametre, embeddinggemma 300M) BGE-M3'e geçildi; ekip onayı bekliyor.
Model ayrıca dense vektörün yanında sparse (kelime ağırlığı) vektör de üretir; ileride hibrit arama için kullanılabilir,
bugün yalnızca dense vektör saklanır.

Karşılaştırma (`ai/evals/knowledge/run_eval.py`; 5 belge, cevabı olan 6 soru, cevabı belgelerde olmayan 2 soru):

| Model | Doğru belge ilk sırada | Doğru belgenin en düşük puanı | En yüksek yanlış belge | En küçük fark | Cevapsız soruda en yüksek | 50 bölüm (CPU) |
| --- | --- | --- | --- | --- | --- | --- |
| **BAAI/bge-m3** | 6/6 | 0,51 | 0,57 | 0,03 | 0,51 | 7,8 sn (Windows) |
| google/embeddinggemma-300m | 6/6 | 0,37 | 0,40 | 0,01 | 0,34 | 2,7 sn (Docker) |

İkisi de doğru belgeyi her soruda ilk sıraya koyuyor; doğru belgeyle en yakın yanlış belge arasındaki fark ikisinde de
küçük. BGE-M3 belge işlemede belirgin biçimde daha yavaş ve daha çok bellek ister. Örnek seti küçüktür; şirketin gerçek
belgeleriyle aynı ölçüm tekrarlanmalıdır.

Önceki karşılaştırma (fastembed modelleri, 5 soru + 2 cevapsız soru; embeddinggemma o zaman seçilmişti):

| Model | Doğru belge ilk sırada | Doğru belgenin en düşük puanı | En yüksek yanlış belge | Cevapsız soruda en yüksek | 50 bölüm (CPU) |
| --- | --- | --- | --- | --- | --- |
| google/embeddinggemma-300m | 5/5 | 0,46 | 0,38 | 0,28 | 7 sn |
| intfloat/multilingual-e5-large | 5/5 | 0,82 | 0,80 | 0,78 | 10 sn |
| Qwen/Qwen3-Embedding-0.6B-Q | 5/5 | 0,39 | 0,37 | 0,30 | 36 sn |
| paraphrase-multilingual-mpnet-base-v2 | 5/5 | 0,29 | 0,35 | 0,39 | 4 sn |

**"Belgelerde yok" kararını model verir, eşik değil.** BGE-M3'ün puanları yüksek ve birbirine yakındır: işle ilgili ama
cevabı belgelerde olmayan sorular 0,50–0,51, cevabı olan soruların doğru bölümü 0,51–0,72 aldı. İkisini ayıran güvenli bir
eşik yoktur. Tamamen konu dışı sorular (hava durumu, yemek tarifi, futbol) ise 0,32–0,42'de kaldı. Bu yüzden eşik
(`KNOWLEDGE_MIN_SCORE`) 0,45'tir: yalnızca soruyla hiç ilgisi olmayan bölümleri eler, öyle bir soruda model hiç çağrılmaz.
Kalan bölümlerin soruyu cevaplayıp cevaplamadığına model karar verir (`found`). Bölümler de bu yüzden kısadır (~600
karakter, 100 karakter örtüşme): birkaç konuyu karıştıran bir bölüm her biri için düşük puan alır.

## Kim ne yapabilir

| İş | Kim | Şirketin yapay zekâ anahtarları |
| --- | --- | --- |
| Belgeleri listelemek, indirmek | Şirketteki herkes | — |
| Soru sormak | Şirketteki herkes | İkisi de açık (`MaySendText`) ve aylık token sınırı dolmamış |
| Belge yüklemek, yeniden işlemek | Şirket Yöneticisi | Yalnızca "Yapay zekâ" açık (`MayTranscribe`; işleme bu makinede) |
| Belge kaldırmak | Şirket Yöneticisi | — (servis kapalıyken de kaldırılır) |

Sayfa bunu `GET /knowledge-base/status` ile öğrenir: `available` (servis ve dizin açık), `askEnabled`, `manageEnabled`.

## Uç noktalar (`/api/v1/knowledge-base`)

| Uç nokta | Açıklama |
| --- | --- |
| `GET status` | `KnowledgeBaseStatusDto { available, askEnabled, manageEnabled }` |
| `GET documents?page=&pageSize=` | `PagedResult<KnowledgeDocumentDto>`; kaldırılmamış belgeler, yeniden eskiye |
| `POST documents` | `multipart/form-data`: `file` (.txt, .md, .docx; en fazla 10 MB), isteğe bağlı `title`. 201 `KnowledgeDocumentDto` |
| `POST documents/{id}/reindex` | Dosyayı yeniden okuyup dizine ekler; 200 `KnowledgeDocumentDto` |
| `POST documents/{id}/remove` | 204. Kayıt ve dosya saklanır (`RemovedAt`), dizinden çıkarılır |
| `GET documents/{id}/file` | Dosyanın kendisi, kendi adıyla |
| `POST ask` | `{ question }` (en fazla 2000) → `KnowledgeAnswerDto { found, answer, sources[{ documentId, title, fileName, excerpt }], warnings, modelName }` |

`KnowledgeDocumentDto`: `id, title, fileName, sizeBytes, status (Indexed | Failed), chunkCount, characterCount, truncated,
createdBy, createdAt, indexedAt`.

## Kurallar

- **Dosya:** `.txt`, `.md`, `.docx`; en fazla 10 MB (`KnowledgeDocumentRules`). PDF okunmaz (metin çıkarmak paket ister).
- **Başlık:** Verilmezse dosya adının uzantısız hali; en fazla 200 karakter.
- **Uzunluk:** Metnin ilk 300.000 karakteri (~150 sayfa) işlenir; uzunsa `truncated` true olur ve listede yazar.
- **İşlenemeyen belge:** Servis ya da dizin cevap vermezse belge `Failed` olarak kaydedilir ve 503 döner ("Belge kaydedildi
  ama arama dizinine eklenemedi…"). "Yeniden işle" tekrar dener. İlk belgede model indirildiği için ilk işleme birkaç
  dakika sürebilir.
- **Kaldırılan belge:** Listelenmez, indirilemez, cevaplarda kaynak olarak gösterilmez. Dizinden çıkarılamadıysa (servis
  kapalı) bölümleri dizinde kalsa da backend onları atar; cevap yalnızca kaldırılmış belgelere dayanıyorsa "bulunamadı" döner.
- **Cevap:** Model yalnızca verilen bölümlerden cevap yazar; bölümler cevabı içermiyorsa `found: false`. Kullandığı bölüm
  numaralarını verir; geçersiz numara atılır ve uyarı eklenir.
- **Kullanım kaydı:** Her işleme (`AiAssistant.KnowledgeIndex`, token yok, model = embedding modeli) ve her soru
  (`KnowledgeAnswer`) `AiUsage`'a yazılır.

## Hatalar

| Durum | Cevap |
| --- | --- |
| Şirket yöneticisi değil (yükleme, yeniden işleme, kaldırma) | 403 "Bu işlem için şirket yöneticisi olmalısınız." |
| Dosya yok, türü ya da boyutu uygun değil | 400, `errors.file` |
| Dosyada metin yok / okunamıyor | 400 "Dosyada metin bulunamadı." / "Dosya okunamadı…" |
| Servis ya da dizin kapalı | 503 "Bilgi bankası bu ortamda açık değil." |
| Şirketin yapay zekâsı kapalı / token sınırı doldu | 503 (diğer yardımcılarla aynı mesajlar) |
| Başka şirketin belgesi | 404 "Belge bulunamadı." |

## Yapay zekâ servisi (`ai/`)

| Uç nokta | Açıklama |
| --- | --- |
| `POST /v1/knowledge/documents` | `{ tenantId, documentId, title, text }` → `{ chunkCount, embeddingModel }`; belgenin eski bölümlerinin yerine geçer |
| `DELETE /v1/knowledge/tenants/{tenantId}/documents/{documentId}` | 204 |
| `POST /v1/knowledge/ask` | `{ tenantId, question, model }` → `{ found, answer, sources[{ documentId, chunkIndex, text, score }], warnings, run, usage }` |

Ayarlar (`ai/.env`): `QDRANT_URL` (boşsa bilgi bankası kapalı; Docker'da compose verir), `KNOWLEDGE_EMBEDDING_MODEL`,
`KNOWLEDGE_MIN_SCORE`, `KNOWLEDGE_MODEL_CACHE`. Paket: `requirements-knowledge.txt` (FlagEmbedding ve fastembed; torch'un CPU
sürümüyle Docker imajı kurar).
İstem: `ai/isdlc_ai/prompts/knowledge/answer.v1.md`.

## Sonraya bırakılanlar

- PDF okuma.
- Proje bazında bilgi bankası (bugün şirket genelinde).
- Sohbet geçmişi ve takip soruları.
- Model değişince belgeleri kendiliğinden yeniden işleme (bugün tek tek "Yeniden işle").
