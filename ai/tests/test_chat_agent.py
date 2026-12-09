import json

from isdlc_ai.agents.chat_agent import ChatAgent, ChatMessage
from isdlc_ai.knowledge import Passage
from isdlc_ai.llm import FakeLlmClient

MESSAGES = [
    ChatMessage("Elif Yılmaz", False, "Demo ne zaman?"),
    ChatMessage("Asistan", True, "Cuma günü."),
    ChatMessage("Mert Kaya", False, "@asistan hangi görevler bekliyor? Bilgi: mert@ornek.com"),
]
PASSAGES = [Passage(10, 0, "İzin Yönetmeliği", "Yıllık izin iki hafta önce istenir.", 0.8)]


def replied(answer, sources):
    return json.dumps({"answer": answer, "sources": sources}, ensure_ascii=False)


def test_reply_SendsConversationProjectAndPassages():
    llm = FakeLlmClient([replied("GRV-002 bekliyor.", [])])

    result = ChatAgent(llm).reply(MESSAGES, "Proje: 14 ERP\n- GRV-002 Kapsam (Bekleyen)", PASSAGES)

    sent = llm.calls[0][1]
    assert "Elif Yılmaz: Demo ne zaman?" in sent
    assert "Asistan: Cuma günü." in sent
    assert "Proje:\nProje: 14 ERP" in sent
    assert "[1] Belge: İzin Yönetmeliği" in sent
    assert "mert@ornek.com" not in sent  # masked like every agent
    assert result.answer == "GRV-002 bekliyor."
    assert result.sources == []
    assert result.run.task == "chat.reply"


def test_reply_NoProjectNoPassages_OnlyTheConversation():
    llm = FakeLlmClient([replied("Merhaba!", [])])

    ChatAgent(llm).reply(MESSAGES[:1], None, [])

    sent = llm.calls[0][1]
    assert "Proje:" not in sent
    assert "Kaynaklar:" not in sent


def test_reply_CitedPassages_InOrderAndUnknownDropped():
    llm = FakeLlmClient([replied("İki hafta önce.", [1, 5, 1])])

    result = ChatAgent(llm).reply(MESSAGES, None, PASSAGES)

    assert [p.document_id for p in result.sources] == [10]
    assert len(result.warnings) == 1
