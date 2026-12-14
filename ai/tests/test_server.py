import json

import pytest
from fastapi.testclient import TestClient

from isdlc_ai.config import Settings
from isdlc_ai.llm import FakeLlmClient, LlmError
from isdlc_ai.server import create_app

KEY = "test-key"
NOTES = "ERP entegrasyonu için test ortamı henüz yok. Müşteri BT erişimi gelecek cuma gönderecek."


class FailingLlm:
    """The model service refuses every call."""

    model_name = "fake"

    def __init__(self, error: LlmError):
        self.error = error

    def generate_json(self, system, user, schema):
        raise self.error


def client(*responses: str, error: LlmError | None = None) -> TestClient:
    def make_llm(model=None):
        return FailingLlm(error) if error is not None else FakeLlmClient(list(responses))

    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    return TestClient(create_app(settings, llm_factory=make_llm), headers={"X-Agent-Key": KEY})


def identified(*risks):
    return json.dumps({"items": list(risks)}, ensure_ascii=False)


RISK = {
    "title": "ERP test ortamı geç gelirse entegrasyon testleri gecikir.",
    "description": None,
    "category": "Teknik",
    "evidence": "ERP entegrasyonu için test ortamı henüz yok.",
}
ASSESSED = json.dumps({"items": [{"risk_no": 1, "probability": 4, "impact": 4, "reason": "Erişim tarihi belirsiz."}]},
                      ensure_ascii=False)
MITIGATED = json.dumps({"items": [{"risk_no": 1, "mitigation": "Müşteri BT'den yazılı termin alınır."}]},
                       ensure_ascii=False)


def test_riskSuggestions_ReturnsScoredRisksInCamelCase():
    response = client(identified(RISK), ASSESSED, MITIGATED).post(
        "/v1/risk/suggestions", json={"projectCode": "ISDLC-2026-014", "sourceText": NOTES, "currentStep": "4.8", "categories": ["Teknik"]})

    assert response.status_code == 200
    body = response.json()
    assert body["invalidCount"] == 0
    assert [run["task"] for run in body["runs"]] == ["risk.identify", "risk.assess", "risk.mitigate"]
    item = body["items"][0]
    assert item["category"] == "Teknik"
    assert (item["probability"], item["impact"]) == (4, 4)
    assert item["assessmentReason"] == "Erişim tarihi belirsiz."
    assert item["mitigation"] == "Müşteri BT'den yazılı termin alınır."
    assert item["evidence"] == RISK["evidence"]
    assert item["warnings"] == []


def test_riskSuggestions_NoRisk_ReturnsEmptyListAfterOneCall():
    response = client(identified()).post(
        "/v1/risk/suggestions", json={"projectCode": "ISDLC-2026-014", "sourceText": NOTES})

    assert response.status_code == 200
    assert response.json()["items"] == []
    assert len(response.json()["runs"]) == 1


def test_riskAssessment_ScoresOneTypedRisk():
    response = client(ASSESSED, MITIGATED).post(
        "/v1/risk/assessment",
        json={"projectCode": "ISDLC-2026-014", "title": "ERP test ortamı geç gelebilir", "description": None})

    assert response.status_code == 200
    body = response.json()
    assert (body["probability"], body["impact"]) == (4, 4)
    assert body["mitigation"] == "Müşteri BT'den yazılı termin alınır."
    assert [run["task"] for run in body["runs"]] == ["risk.assess", "risk.mitigate"]


def test_riskAssessment_BlankTitle_IsRejected():
    response = client().post("/v1/risk/assessment", json={"projectCode": "ISDLC-2026-014", "title": ""})

    assert response.status_code == 422


@pytest.mark.parametrize("path, body", [
    ("/v1/risk/suggestions", {"projectCode": "P", "sourceText": NOTES}),
    ("/v1/risk/assessment", {"projectCode": "P", "title": "Risk"}),
])
def test_riskEndpoints_WrongKey_Return401(path, body):
    response = client().post(path, json=body, headers={"X-Agent-Key": "yanlis"})

    assert response.status_code == 401


def test_riskSuggestions_ModelQuotaFull_Returns503WithTurkishMessage():
    response = client(error=LlmError("quota", code=429)).post(
        "/v1/risk/suggestions", json={"projectCode": "P", "sourceText": NOTES})

    assert response.status_code == 503
    assert "kotası doldu" in response.json()["detail"]


def test_riskSuggestions_BrokenModelAnswerTwice_Returns503():
    response = client("bozuk", "yine bozuk").post(
        "/v1/risk/suggestions", json={"projectCode": "P", "sourceText": NOTES})

    assert response.status_code == 503
    assert "geçerli bir cevap" in response.json()["detail"]


# ---------- meeting suggestions: open issues and the minutes draft ----------

MEETING_NOTES = "Katılımcılar: Elif Yılmaz, Can Öztürk. Ekran taslaklarını Can Öztürk cuma gününe kadar hazırlayacak."
OPEN_ISSUES = json.dumps({"summary": "Ekran taslakları konuşuldu.", "items": [{
    "type": "Action", "title": "Ekran taslakları", "description": None, "owner_name": "Can Öztürk",
    "due_date": "2026-11-13", "evidence": "Ekran taslaklarını Can Öztürk cuma gününe kadar hazırlayacak."}]},
    ensure_ascii=False)
MINUTES = json.dumps({"meeting_type": "General", "type_reason": "Ekranlar ayrıntılı konuşulmuş.",
                      "participants": [{"name": "Elif Yılmaz", "role": None}, {"name": "Can Öztürk", "role": None}],
                      "agenda": ["Ekran taslakları", "Takvim"], "summary": "Ekran taslakları konuşuldu.",
                      "next_steps": ["Taslaklar müşteriye gönderilecek"]},
                     ensure_ascii=False)
MEETING_BODY = {"projectCode": "ISDLC-2026-014", "meetingDate": "2026-11-10", "notes": MEETING_NOTES}


def test_meetingSuggestions_ReturnsOpenIssuesAndMinutesDraft():
    response = client(OPEN_ISSUES, MINUTES).post("/v1/meeting/suggestions", json=MEETING_BODY)

    assert response.status_code == 200
    body = response.json()
    assert body["items"][0]["title"] == "Ekran taslakları"
    assert body["minutes"] == {
        "type": "General",
        "typeReason": "Ekranlar ayrıntılı konuşulmuş.",
        "participants": [{"name": "Elif Yılmaz", "role": None}, {"name": "Can Öztürk", "role": None}],
        "agenda": "- Ekran taslakları\n- Takvim",
        "summary": "Ekran taslakları konuşuldu.",
        "nextSteps": "- Taslaklar müşteriye gönderilecek",
        "warnings": [],
    }
    assert body["minutesRun"]["task"] == "meeting.minutes"


def test_meetingSuggestions_MinutesTaskFails_StillReturnsOpenIssues():
    response = client(OPEN_ISSUES, "bozuk", "yine bozuk").post("/v1/meeting/suggestions", json=MEETING_BODY)

    assert response.status_code == 200
    assert len(response.json()["items"]) == 1
    assert response.json()["minutes"] is None


def test_meetingSuggestions_UnknownMeetingType_ReturnsNoMinutes():
    bad = json.dumps({"meeting_type": "Party", "type_reason": "", "participants": [{"name": "Elif"}], "agenda": ["Konu"]})

    response = client(OPEN_ISSUES, bad).post("/v1/meeting/suggestions", json=MEETING_BODY)

    assert response.status_code == 200
    assert response.json()["minutes"] is None


def test_requestDraft_ReturnsTheFormInCamelCase():
    answer = json.dumps({
        "name": "Depo stok takip ekranı",
        "description": "Stok durumu anlık izlenecek.\n\nTalep eden: Ayşe Kaya",
        "type": "Bug",
        "priority": "Urgent",
        "due_date": "2026-12-31",
        "warnings": [],
    }, ensure_ascii=False)

    response = client(answer).post("/v1/request/draft", json={
        "emailText": "Ayşe Kaya (ayse.kaya@ornek.com): Depo stok takip ekranı istiyoruz, yıl sonuna kadar.",
        "today": "2026-11-20",
    })

    assert response.status_code == 200
    body = response.json()
    assert body["name"] == "Depo stok takip ekranı"
    assert body["description"].endswith("Talep eden: Ayşe Kaya")
    assert (body["type"], body["priority"]) == ("Bug", "Urgent")
    assert body["dueDate"] == "2026-12-31"
    assert "requesterContact" not in body
    assert body["run"]["promptVersion"] == "request/from_email.v2"


def test_requestDraft_WithoutKey_Is401():
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    plain = TestClient(create_app(settings, llm_factory=lambda model: FakeLlmClient([])))

    response = plain.post("/v1/request/draft", json={"emailText": "Talep", "today": "2026-11-20"})

    assert response.status_code == 401


class FakeTranscriber:
    model_name = "fake-whisper"

    def __init__(self, text="Merhaba.\nToplantıya başlayalım.", error=None):
        self.text, self.error, self.received = text, error, None

    def transcribe(self, path):
        from isdlc_ai.transcription import Transcript

        self.received = path.read_bytes()
        if self.error:
            raise self.error
        return Transcript(self.text, 61.4, "tr", self.model_name)


def transcribing(transcriber) -> TestClient:
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    app = create_app(settings, llm_factory=lambda model: FakeLlmClient([]), transcriber=transcriber)
    return TestClient(app, headers={"X-Agent-Key": KEY})


def test_transcribe_ReturnsTheTextAndRemovesTheFile():
    fake = FakeTranscriber()

    response = transcribing(fake).post("/v1/meeting/transcribe", content=b"fake audio bytes")

    assert response.status_code == 200
    assert response.json() == {
        "text": "Merhaba.\nToplantıya başlayalım.",
        "durationSeconds": 61,
        "language": "tr",
        "truncated": False,
        "modelName": "fake-whisper",
        "usage": {"model": "fake-whisper", "inputTokens": None, "outputTokens": None, "audioSeconds": 61},
    }
    assert fake.received == b"fake audio bytes"


def test_transcribe_LongTextIsCutToTheNotesLimit():
    from isdlc_ai.server import MAX_MEETING_NOTES

    response = transcribing(FakeTranscriber(text="a" * (MAX_MEETING_NOTES + 5))).post(
        "/v1/meeting/transcribe", content=b"x")

    assert len(response.json()["text"]) == MAX_MEETING_NOTES
    assert response.json()["truncated"] is True


def test_transcribe_UnreadableFile_Is400():
    from isdlc_ai.transcription import TranscriptionError

    response = transcribing(FakeTranscriber(error=TranscriptionError("not audio"))).post(
        "/v1/meeting/transcribe", content=b"not audio")

    assert response.status_code == 400
    assert response.json()["detail"] == "Kayıt okunamadı; ses ya da video dosyası seçin."


def test_transcribe_EmptyBody_Is400():
    response = transcribing(FakeTranscriber()).post("/v1/meeting/transcribe", content=b"")

    assert response.status_code == 400


def test_transcribe_NotInstalled_Is503AndHealthSaysSo(monkeypatch):
    monkeypatch.setattr("isdlc_ai.server.transcription_available", lambda: False)
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    off = TestClient(create_app(settings, llm_factory=lambda model: FakeLlmClient([])), headers={"X-Agent-Key": KEY})

    assert off.get("/health").json()["transcriptionAvailable"] is False
    assert off.post("/v1/meeting/transcribe", content=b"x").status_code == 503


# ---- The company's model and the usage record (Faz 7 · A9) ----


class CountingLlm(FakeLlmClient):
    """A fake that also reports tokens, like Gemini's usage metadata."""

    def generate_json(self, system, user, schema):
        from isdlc_ai.llm import LlmResult

        result = super().generate_json(system, user, schema)
        return LlmResult(result.text, input_tokens=100, output_tokens=20)


def test_requestDraft_TheCompanysModel_IsAskedFor():
    asked = []

    def make_llm(model):
        asked.append(model)
        empty = dict.fromkeys(["name", "description", "due_date"])
        return FakeLlmClient([json.dumps({**empty, "warnings": []})], model_name=model or "fake")

    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    response = TestClient(create_app(settings, llm_factory=make_llm), headers={"X-Agent-Key": KEY}).post(
        "/v1/request/draft", json={"emailText": "Talep var.", "today": "2026-11-26", "model": "gemini-x-pro"})

    assert response.status_code == 200
    assert asked == ["gemini-x-pro"]
    assert response.json()["usage"]["model"] == "gemini-x-pro"


def test_riskSuggestions_Usage_AddsUpEveryCall():
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    app = create_app(settings, llm_factory=lambda model: CountingLlm([identified(RISK), ASSESSED, MITIGATED]))

    response = TestClient(app, headers={"X-Agent-Key": KEY}).post(
        "/v1/risk/suggestions", json={"projectCode": "14", "sourceText": NOTES})

    assert response.status_code == 200
    assert response.json()["usage"] == {"model": "fake", "inputTokens": 300, "outputTokens": 60, "audioSeconds": None}


def test_riskSuggestions_NoTokensReported_UsageHasOnlyTheModel():
    response = client(identified()).post("/v1/risk/suggestions", json={"projectCode": "14", "sourceText": NOTES})

    assert response.json()["usage"] == {"model": "fake", "inputTokens": None, "outputTokens": None, "audioSeconds": None}


def test_models_ListsWhatTheCompanyCanChoose():
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key="k", gemini_model="gemini-a", agent_service_key=KEY)
    app = create_app(settings, llm_factory=lambda model: FakeLlmClient([]), model_lister=lambda: ["gemini-a", "gemini-b"])

    response = TestClient(app, headers={"X-Agent-Key": KEY}).get("/v1/models")

    assert response.status_code == 200
    assert response.json() == {"models": ["gemini-a", "gemini-b"], "defaultModel": "gemini-a"}


def test_models_NoModelConfigured_IsEmpty():
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)

    response = TestClient(create_app(settings), headers={"X-Agent-Key": KEY}).get("/v1/models")

    assert response.json() == {"models": [], "defaultModel": None}


def test_models_ProviderFails_Is503():
    def failing():
        raise LlmError("down", 503)

    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key="k", gemini_model="gemini-a", agent_service_key=KEY)
    app = create_app(settings, llm_factory=lambda model: FakeLlmClient([]), model_lister=failing)

    assert TestClient(app, headers={"X-Agent-Key": KEY}).get("/v1/models").status_code == 503


def test_models_WithoutKey_Is401():
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)

    assert TestClient(create_app(settings)).get("/v1/models").status_code == 401


def test_templateDraft_ReturnsTheTemplateInCamelCase():
    answer = json.dumps({
        "name": "Depo projesi",
        "description": None,
        "milestones": [{"name": "Keşif", "description": None}],
        "work_items": [
            {"title": "Depoyu yerinde gör", "description": None, "milestone_no": 1, "priority": "None",
             "requires_approval": False, "waits_for": []},
            {"title": "Maliyeti onayla", "description": None, "milestone_no": 1, "priority": "High",
             "requires_approval": True, "waits_for": [1]},
        ],
        "warnings": [],
    }, ensure_ascii=False)

    response = client(answer).post("/v1/template/draft", json={"sourceText": "Önce depo gezilir, sonra maliyet onaylanır."})

    assert response.status_code == 200
    body = response.json()
    assert body["milestones"] == [{"key": "m1", "name": "Keşif", "description": None}]
    assert body["workItems"][1] == {"key": "w2", "milestoneKey": "m1", "title": "Maliyeti onayla", "description": None,
                                    "priority": "High", "requiresApproval": True}
    assert body["links"] == [{"workItemKey": "w2", "waitsForKey": "w1"}]
    assert body["run"]["promptVersion"] == "template/from_text.v1"


def test_templateDraft_EmptyText_Is422():
    response = client().post("/v1/template/draft", json={"sourceText": ""})

    assert response.status_code == 422


# ---- Bilgi bankası (knowledge base) ----


def knowing(*responses: str, llm_calls: list | None = None):
    """A service with an in-memory index and the word-hash embedder from test_knowledge.py."""
    from qdrant_client import QdrantClient

    from isdlc_ai.knowledge import KnowledgeStore
    from tests.test_knowledge import WordEmbedder

    fakes = []

    def make_llm(model=None):
        fake = FakeLlmClient(list(responses))
        fakes.append(fake)
        return fake

    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    store = KnowledgeStore(QdrantClient(":memory:"), WordEmbedder())
    app = create_app(settings, llm_factory=make_llm, knowledge=store)
    return TestClient(app, headers={"X-Agent-Key": KEY}), fakes


LEAVE_TEXT = "Yıllık izin talepleri en az iki hafta önce insan kaynakları portalından yapılır."


def test_knowledgeIndex_ReturnsPassageCountAndModel():
    service, _ = knowing()

    response = service.post(
        "/v1/knowledge/documents", json={"tenantId": 1, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    assert response.status_code == 200
    assert response.json() == {"chunkCount": 1, "embeddingModel": "test/word-hash"}


def test_knowledgeAsk_AnswersFromTheCompanysPassages():
    service, fakes = knowing(json.dumps({"found": True, "answer": "İki hafta önce, portaldan.", "sources": [1]},
                                        ensure_ascii=False))
    service.post("/v1/knowledge/documents", json={"tenantId": 1, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    response = service.post("/v1/knowledge/ask", json={"tenantId": 1, "question": "Yıllık izin talepleri nereden yapılır?"})

    assert response.status_code == 200
    body = response.json()
    assert body["found"] is True
    assert body["answer"] == "İki hafta önce, portaldan."
    assert [(s["documentId"], s["chunkIndex"], s["text"]) for s in body["sources"]] == [(10, 0, LEAVE_TEXT)]
    assert body["run"]["task"] == "knowledge.answer"
    assert "İzin" in fakes[0].calls[0][1]


def test_knowledgeAsk_NothingClose_NotFoundWithoutCallingTheModel():
    service, fakes = knowing()
    service.post("/v1/knowledge/documents", json={"tenantId": 1, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    # Another company asks: its index is empty
    response = service.post("/v1/knowledge/ask", json={"tenantId": 2, "question": "Yıllık izin talepleri"})

    assert response.json() == {"found": False, "answer": None, "sources": [], "warnings": [], "run": None, "usage": None}
    assert fakes == []


def test_knowledgeRemove_TakesTheDocumentOutOfSearch():
    service, fakes = knowing()
    service.post("/v1/knowledge/documents", json={"tenantId": 1, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    assert service.delete("/v1/knowledge/tenants/1/documents/10").status_code == 204
    assert service.post("/v1/knowledge/ask", json={"tenantId": 1, "question": "Yıllık izin"}).json()["found"] is False


def test_knowledge_NotConfigured_Is503AndHealthSaysSo():
    settings = Settings(isdlc_api_url="http://localhost", gemini_api_key=None, gemini_model=None, agent_service_key=KEY)
    off = TestClient(create_app(settings, llm_factory=lambda model: FakeLlmClient([])), headers={"X-Agent-Key": KEY})

    assert off.get("/health").json()["knowledgeAvailable"] is False
    response = off.post("/v1/knowledge/ask", json={"tenantId": 1, "question": "?"})
    assert response.status_code == 503
    assert response.json()["detail"] == "Bilgi bankası bu ortamda açık değil."


@pytest.mark.parametrize("method, path, body", [
    ("post", "/v1/knowledge/documents", {"tenantId": 1, "documentId": 1, "title": "a", "text": "b"}),
    ("post", "/v1/knowledge/ask", {"tenantId": 1, "question": "?"}),
    ("delete", "/v1/knowledge/tenants/1/documents/1", None),
])
def test_knowledge_WithoutKey_Is401(method, path, body):
    service, _ = knowing()
    service.headers.pop("X-Agent-Key")

    response = service.request(method.upper(), path, json=body)

    assert response.status_code == 401


def test_knowledgeIndex_NoCompany_Is422():
    service, _ = knowing()

    response = service.post(
        "/v1/knowledge/documents", json={"tenantId": 0, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    assert response.status_code == 422

# ---- Mesajlar (chat) ----

CHAT = {
    "tenantId": 1,
    "messages": [{"author": "Elif Yılmaz", "isAssistant": False, "text": "@asistan yıllık izin talepleri nereden yapılır?"}],
    "projectContext": "Proje: 14 ERP",
    "useKnowledge": True,
}


def test_chatReply_UsesTheCompanysPassagesForTheLatestMessage():
    service, fakes = knowing(json.dumps({"answer": "Portaldan yapılır.", "sources": [1]}, ensure_ascii=False))
    service.post("/v1/knowledge/documents", json={"tenantId": 1, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    response = service.post("/v1/chat/reply", json=CHAT)

    assert response.status_code == 200
    body = response.json()
    assert body["answer"] == "Portaldan yapılır."
    assert [s["documentId"] for s in body["sources"]] == [10]
    assert body["run"]["task"] == "chat.reply"
    sent = fakes[0].calls[0][1]
    assert "[1] Belge: İzin" in sent
    assert "Proje: 14 ERP" in sent


def test_chatReply_WithoutKnowledge_AnswersFromTheConversation():
    service = client(json.dumps({"answer": "Merhaba!", "sources": []}, ensure_ascii=False))

    response = service.post("/v1/chat/reply", json={**CHAT, "useKnowledge": True})

    assert response.status_code == 200
    assert response.json()["sources"] == []


def test_chatReply_OtherCompanysPassagesAreNotUsed():
    service, fakes = knowing(json.dumps({"answer": "Bilmiyorum.", "sources": []}, ensure_ascii=False))
    service.post("/v1/knowledge/documents", json={"tenantId": 1, "documentId": 10, "title": "İzin", "text": LEAVE_TEXT})

    service.post("/v1/chat/reply", json={**CHAT, "tenantId": 2})

    assert "Kaynaklar:" not in fakes[0].calls[0][1]


def test_chatReply_NoMessages_Is422():
    assert client().post("/v1/chat/reply", json={**CHAT, "messages": []}).status_code == 422


def test_requestTriage_ReturnsTheTriageInCamelCase():
    answer = json.dumps({"outcome": "duplicate", "suggested_type": "Feature", "duplicate_of": "19",
                         "message": "19 aynı ekranı istiyor."}, ensure_ascii=False)

    response = client(answer).post("/v1/request/triage", json={
        "request": {"code": "21", "name": "Şoför ekranı", "description": "Teslimat ekranı.", "type": "Unsure"},
        "others": [{"code": "19", "name": "Teslimat ekranı", "description": "", "status": "UnderReview"}],
    })

    assert response.status_code == 200
    body = response.json()
    assert (body["outcome"], body["suggestedType"], body["duplicateOf"]) == ("duplicate", "Feature", "19")
    assert body["message"] == "19 aynı ekranı istiyor."
    assert body["run"]["promptVersion"] == "request/triage.v1"


def test_requestTriage_UnknownType_Is422():
    response = client().post("/v1/request/triage", json={
        "request": {"code": "21", "name": "Talep", "type": "Story"}, "others": []})

    assert response.status_code == 422


# ---- Template from a diagram (.eddx) ----


def test_templateGroup_ReturnsMilestonesAndAssignmentsInCamelCase():
    answer = json.dumps({"milestones": [{"name": "Analiz"}], "items": [{"no": 1, "milestone_no": 1, "requires_approval": True}],
                         "warnings": []}, ensure_ascii=False)

    response = client(answer).post("/v1/template/group", json={
        "flowName": "Eğitim", "items": [{"key": "w1", "title": "Eğitim planı onaylanır", "isDecision": False}]})

    assert response.status_code == 200
    body = response.json()
    assert body["milestones"] == [{"key": "m1", "name": "Analiz", "description": None}]
    assert body["assignments"] == [{"workItemKey": "w1", "milestoneKey": "m1", "requiresApproval": True}]
    assert body["run"]["task"] == "template.group"


def test_templateGroup_NoItems_Is422():
    assert client().post("/v1/template/group", json={"flowName": "Boş", "items": []}).status_code == 422
