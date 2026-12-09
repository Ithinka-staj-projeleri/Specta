"""Compares embedding models for the Bilgi Bankası on Turkish samples (docs/knowledge-base.md → Embedding modeli).

    .venv/Scripts/python evals/knowledge/run_eval.py [model ...]   (from the ai/ folder; downloads the models once)

Each model indexes the same made-up company documents the way the service does (split_text, the model's prefixes) and
answers the same questions. For a question with an answer, the right document should come first and score clearly above
the best wrong one; for a question the documents do not answer, every passage should score low. No text model is called.
"""

import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from isdlc_ai.knowledge import make_embedder, split_text  # noqa: E402

DOCUMENTS = {
    "İzin Yönetmeliği": (
        "Yıllık izin talepleri en az iki hafta önce insan kaynakları portalından yapılır. Yöneticinin onayı olmadan izin "
        "kesinleşmez. Bir yılda kullanılmayan izin günleri bir sonraki yıla en fazla beş gün olarak devreder.\n\n"
        "Mazeret izni (evlilik, doğum, vefat) için belge portala yüklenir; mazeret izinleri yıllık izinden düşülmez."
    ),
    "Masraf Süreci": (
        "Seyahat ve temsil masrafları ay sonuna kadar masraf formuyla muhasebeye bildirilir. Fişlerin aslı formla birlikte "
        "teslim edilir; fotoğrafı kabul edilmez. 2.000 TL üzerindeki masraflar için önceden bölüm müdürünün onayı alınır."
    ),
    "Bilgi Güvenliği": (
        "Parolalar en az 12 karakter olur ve 90 günde bir değiştirilir. Şirket dışından erişim yalnızca VPN ile yapılır. "
        "Müşteri verisi kişisel bilgisayarlara ya da USB belleklere kopyalanmaz.\n\n"
        "Şüpheli bir e-posta geldiğinde bağlantıya tıklanmaz, bilgi güvenliği ekibine iletilir."
    ),
    "Yazılım Teslim Süreci": (
        "Her sürüm önce test ortamına kurulur ve test ekibinin onayından sonra canlıya alınır. Canlıya alma Salı ve "
        "Perşembe günleri 18.00'den sonra yapılır. Acil düzeltmeler için proje yöneticisinin yazılı onayı yeterlidir.\n\n"
        "Her teslimden sonra sürüm notları müşteriye e-postayla gönderilir."
    ),
    "Toplantı Kuralları": (
        "Müşteri toplantılarından sonra tutanak 24 saat içinde sisteme girilir. Tutanaktaki aksiyonlar açık konu olarak "
        "aktarılır ve her birine sorumlu ile termin verilir."
    ),
}

# (question, the document that answers it; None when no document does)
QUESTIONS = [
    ("Yıllık izni ne kadar önceden istemem gerekiyor?", "İzin Yönetmeliği"),
    ("Taksi fişini muhasebeye ne zamana kadar vermeliyim?", "Masraf Süreci"),
    ("Evden çalışırken şirket sistemlerine nasıl bağlanırım?", "Bilgi Güvenliği"),
    ("Canlıya geçiş hangi günler yapılabilir?", "Yazılım Teslim Süreci"),
    ("Toplantı notlarını ne kadar sürede girmem lazım?", "Toplantı Kuralları"),
    ("Kullanılmayan izin günlerim sonraki yıla geçer mi?", "İzin Yönetmeliği"),
    ("Şirket aracını hafta sonu kullanabilir miyim?", None),
    ("Yemek kartı bakiyesi ne zaman yüklenir?", None),
]

DEFAULT_MODELS = ["google/embeddinggemma-300m", "BAAI/bge-m3"]


def cosine(a: list[float], b: list[float]) -> float:
    dot = sum(x * y for x, y in zip(a, b))
    norm = (sum(x * x for x in a) ** 0.5) * (sum(y * y for y in b) ** 0.5)
    return dot / norm if norm else 0.0


def evaluate(model_name: str) -> dict:
    embedder = make_embedder(model_name)
    passages = [(title, chunk) for title, text in DOCUMENTS.items() for chunk in split_text(text)]

    started = time.perf_counter()
    embedder.embed_passages(["ısınma"])  # loads (and on first use downloads) the model outside the timing
    load_seconds = time.perf_counter() - started

    started = time.perf_counter()
    vectors = embedder.embed_passages([chunk for _, chunk in passages] * 5)[: len(passages)]
    passage_seconds = (time.perf_counter() - started) / (len(passages) * 5) * 50

    top_right, right_scores, wrong_scores, unanswered_scores = 0, [], [], []
    for question, answer in QUESTIONS:
        query = embedder.embed_query(question)
        best: dict[str, float] = {}
        for (title, _), vector in zip(passages, vectors):
            best[title] = max(best.get(title, -1.0), cosine(query, vector))
        ranked = sorted(best.items(), key=lambda item: item[1], reverse=True)
        if answer is None:
            unanswered_scores.append(ranked[0][1])
            continue
        top_right += ranked[0][0] == answer
        right_scores.append(best[answer])
        wrong_scores.append(max(score for title, score in best.items() if title != answer))

    answered = sum(1 for _, answer in QUESTIONS if answer)
    return {
        "model": model_name,
        "top": f"{top_right}/{answered}",
        "right_min": min(right_scores),
        "wrong_max": max(wrong_scores),
        "margin_min": min(r - w for r, w in zip(right_scores, wrong_scores)),
        "unanswered_max": max(unanswered_scores),
        "per_50": passage_seconds,
        "load": load_seconds,
    }


def main() -> None:
    models = sys.argv[1:] or DEFAULT_MODELS
    print("| Model | Doğru belge ilk sırada | Doğru belgenin en düşük puanı | En yüksek yanlış belge "
          "| En küçük fark | Cevapsız soruda en yüksek | 50 bölüm (CPU) |")
    print("| --- | --- | --- | --- | --- | --- | --- |")
    for name in models:
        r = evaluate(name)
        print(f"| {r['model']} | {r['top']} | {r['right_min']:.2f} | {r['wrong_max']:.2f} | {r['margin_min']:.2f} "
              f"| {r['unanswered_max']:.2f} | {r['per_50']:.1f} sn |", flush=True)


if __name__ == "__main__":
    main()
