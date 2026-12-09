import hashlib
import math
import re

import pytest
from qdrant_client import QdrantClient

from isdlc_ai.knowledge import (
    CHUNK_SIZE, DEFAULT_EMBEDDING_MODEL, FastEmbedder, FlagEmbedder, KnowledgeError, KnowledgeStore, make_embedder,
    split_text,
)


class WordEmbedder:
    """Stands in for the local model: a text's words hashed into a vector, so texts sharing words are close."""

    model_name = "test/word-hash"
    dimension = 64

    def embed_passages(self, texts):
        return [self._vector(t) for t in texts]

    def embed_query(self, text):
        return self._vector(text)

    def _vector(self, text):
        vector = [0.0] * self.dimension
        for word in re.findall(r"\w+", text.lower()):
            vector[int(hashlib.md5(word.encode()).hexdigest(), 16) % self.dimension] += 1.0
        norm = math.sqrt(sum(v * v for v in vector)) or 1.0
        return [v / norm for v in vector]


def store() -> KnowledgeStore:
    return KnowledgeStore(QdrantClient(":memory:"), WordEmbedder())


LEAVE = "Yıllık izin talepleri en az iki hafta önce insan kaynakları portalından yapılır ve yönetici onaylar."
EXPENSE = "Masraf formu ay sonuna kadar fiş ve faturalarla birlikte muhasebeye teslim edilir."


def test_splitText_ShortText_IsOnePassage():
    assert split_text("  Kısa   bir metin.  ") == ["Kısa bir metin."]


def test_splitText_Empty_HasNoPassage():
    assert split_text(" \n\n ") == []


def test_splitText_LongText_CutsAtSentencesWithOverlapAndNoPassageTooLong():
    sentences = [f"Bu {i}. cümle bilgi bankası için yazılmış örnek bir cümledir." for i in range(100)]
    chunks = split_text(" ".join(sentences))

    assert len(chunks) > 1
    assert all(len(chunk) <= CHUNK_SIZE for chunk in chunks)
    # Cut after a sentence, not inside a word
    assert all(chunk.endswith(".") for chunk in chunks)
    # Consecutive passages share some text, so a boundary sentence is found from both sides
    assert chunks[1].split(" ")[1] in chunks[0]


def test_splitText_PrefersParagraphBreaks():
    first = "A" * 600
    second = "B " * 300
    chunks = split_text(f"{first}\n\n{second}")

    assert chunks[0] == first


def test_search_FindsTheDocumentThatAnswers():
    index = store()
    index.index(1, 10, "İzin Yönetmeliği", LEAVE)
    index.index(1, 11, "Masraf Süreci", EXPENSE)

    found = index.search(1, "Yıllık izin talepleri nereden yapılır?", limit=6, min_score=0.2)

    assert found[0].document_id == 10
    assert found[0].title == "İzin Yönetmeliği"
    assert found[0].text == LEAVE


def test_search_NeverReturnsAnotherCompanysPassages():
    index = store()
    index.index(1, 10, "İzin", LEAVE)
    index.index(2, 20, "İzin", LEAVE)

    found = index.search(2, "Yıllık izin talepleri", limit=6, min_score=0.0)

    assert {p.document_id for p in found} == {20}


def test_search_BelowMinScore_FindsNothing():
    index = store()
    index.index(1, 10, "İzin", LEAVE)

    assert index.search(1, "sunucu yedekleme saati", limit=6, min_score=0.5) == []


def test_index_Again_ReplacesThePassages():
    index = store()
    index.index(1, 10, "Süreç", LEAVE)

    count = index.index(1, 10, "Süreç", EXPENSE)

    found = index.search(1, "izin masraf fatura", limit=6, min_score=0.0)
    assert count == 1
    assert [p.text for p in found] == [EXPENSE]


def test_remove_TakesOnlyThatDocumentOut():
    index = store()
    index.index(1, 10, "İzin", LEAVE)
    index.index(1, 11, "Masraf", EXPENSE)
    index.index(2, 10, "İzin", LEAVE)  # same document id in another company

    index.remove(1, 10)

    assert {p.document_id for p in index.search(1, "izin masraf", limit=6, min_score=0.0)} == {11}
    assert {p.document_id for p in index.search(2, "izin", limit=6, min_score=0.0)} == {10}


def test_remove_NeverIndexed_DoesNothing():
    store().remove(1, 99)


def test_index_DatabaseFails_RaisesKnowledgeError():
    class BrokenClient:
        def collection_exists(self, name):
            raise ConnectionError("refused")

    with pytest.raises(KnowledgeError):
        KnowledgeStore(BrokenClient(), WordEmbedder()).index(1, 10, "İzin", LEAVE)


def test_makeEmbedder_BgeM3_UsesFlagEmbeddingWithoutLoadingTheModel():
    embedder = make_embedder("BAAI/bge-m3")

    assert isinstance(embedder, FlagEmbedder)
    assert embedder.dimension == 1024
    assert embedder._model is None  # loaded on the first text, not at startup


def test_makeEmbedder_OtherModel_UsesFastembed():
    pytest.importorskip("fastembed")

    assert isinstance(make_embedder("google/embeddinggemma-300m"), FastEmbedder)


def test_defaultEmbeddingModel_IsBgeM3():
    assert DEFAULT_EMBEDDING_MODEL == "BAAI/bge-m3"
