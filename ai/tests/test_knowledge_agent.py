import json

from isdlc_ai.agents.knowledge_agent import KnowledgeAgent
from isdlc_ai.knowledge import Passage
from isdlc_ai.llm import FakeLlmClient

PASSAGES = [
    Passage(10, 0, "İzin Yönetmeliği", "Yıllık izin en az iki hafta önce portaldan istenir. Bilgi: ik@ornek.com", 0.8),
    Passage(11, 2, "Masraf Süreci", "Masraf formu ay sonuna kadar muhasebeye verilir.", 0.4),
]


def answered(found, answer, sources):
    return json.dumps({"found": found, "answer": answer, "sources": sources}, ensure_ascii=False)


def test_answer_ReturnsTheCitedPassagesInOrder():
    llm = FakeLlmClient([answered(True, "İki hafta önce portaldan istenir.", [1])])

    result = KnowledgeAgent(llm).answer("İzin ne zaman istenir?", PASSAGES)

    assert result.found
    assert result.answer == "İki hafta önce portaldan istenir."
    assert [p.document_id for p in result.sources] == [10]
    assert result.warnings == []
    assert result.run.task == "knowledge.answer"


def test_answer_SendsNumberedPassagesAndMasksPersonalData():
    llm = FakeLlmClient([answered(True, "Yazın: [EPOSTA_1]", [1])])

    result = KnowledgeAgent(llm).answer("Kime yazılır?", PASSAGES)

    sent = llm.calls[0][1]
    assert "[1] Belge: İzin Yönetmeliği" in sent
    assert "[2] Belge: Masraf Süreci" in sent
    assert "ik@ornek.com" not in sent
    # The answer gets the real value back
    assert result.answer == "Yazın: ik@ornek.com"


def test_answer_NotFound_HasNoAnswerOrSources():
    llm = FakeLlmClient([answered(False, None, [])])

    result = KnowledgeAgent(llm).answer("Yemekhane saat kaçta açılır?", PASSAGES)

    assert not result.found
    assert result.answer is None
    assert result.sources == []


def test_answer_FoundButEmpty_CountsAsNotFound():
    llm = FakeLlmClient([answered(True, "  ", [1])])

    assert not KnowledgeAgent(llm).answer("?", PASSAGES).found


def test_answer_UnknownOrRepeatedSource_IsDroppedWithWarning():
    llm = FakeLlmClient([answered(True, "Cevap.", [2, 7, 2])])

    result = KnowledgeAgent(llm).answer("Masraf?", PASSAGES)

    assert [p.document_id for p in result.sources] == [11]
    assert result.warnings == ["Cevap olmayan bir kaynağa (7) dayandı; o kaynak gösterilmedi."]


def test_answer_NoSourceGiven_Warns():
    llm = FakeLlmClient([answered(True, "Cevap.", [])])

    result = KnowledgeAgent(llm).answer("Masraf?", PASSAGES)

    assert result.found
    assert result.warnings == ["Cevap hangi belgeye dayandığını söylemedi; dikkatli değerlendirin."]
