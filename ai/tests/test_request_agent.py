import json
from datetime import date

from isdlc_ai.agents.request_agent import RequestAgent
from isdlc_ai.llm import FakeLlmClient

EMAIL = (
    "Kimden: Ayşe Kaya <ayse.kaya@ornek.com>\n"
    "Tarih: 18 Kasım 2026\n"
    "Konu: Depo stok takip ekranı\n\n"
    "Merhaba, depodaki ürünlerin stok durumunu anlık izleyebileceğimiz bir ekran istiyoruz. "
    "Yıl sonuna kadar kullanmaya başlamak istiyoruz. Telefon: 0532 111 22 33\n"
    "Ayşe Kaya, Örnek Lojistik A.Ş."
)
TODAY = date(2026, 11, 20)


def answer(**fields):
    base = {
        "name": "Depo stok takip ekranı",
        "description": "Depodaki ürünlerin stok durumunun anlık izlenmesi isteniyor.\n\nTalep eden: Ayşe Kaya (Örnek Lojistik A.Ş.)",
        "type": "Feature",
        "priority": "High",
        "due_date": "2026-12-31",
        "warnings": [],
    }
    return json.dumps(base | fields, ensure_ascii=False)


def draft(**fields):
    return RequestAgent(FakeLlmClient([answer(**fields)])).draft_from_email(EMAIL, TODAY).draft


def test_draftFromEmail_FillsTheForm():
    llm = FakeLlmClient([answer()])

    result = RequestAgent(llm).draft_from_email(EMAIL, TODAY)

    d = result.draft
    assert d.name == "Depo stok takip ekranı"
    assert d.description.endswith("Talep eden: Ayşe Kaya (Örnek Lojistik A.Ş.)")
    assert d.type == "Feature"
    assert d.priority == "High"
    assert d.due_date == date(2026, 12, 31)
    assert d.warnings == []
    assert result.run.prompt_version == "request/from_email.v2"
    assert result.run.masked_count == 2  # e-mail and phone


def test_draftFromEmail_SendsNoPersonalDataToTheModel():
    llm = FakeLlmClient([answer()])

    RequestAgent(llm).draft_from_email(EMAIL, TODAY)

    _, user = llm.calls[0]
    assert "ayse.kaya@ornek.com" not in user
    assert "0532 111 22 33" not in user
    assert "Bugünün tarihi: 2026-11-20" in user


def test_draftFromEmail_MadeUpPlaceholderIsRemovedFromTheDescription():
    d = draft(description="Stok ekranı isteniyor. [TELEFON_7]")

    assert d.description == "Stok ekranı isteniyor."
    assert "Açıklamadaki iletişim bilgisi çıkarıldı; gerekirse elle ekleyin." in d.warnings


def test_draftFromEmail_BadDateAndTooLongNameAreDroppedTheRestIsKept():
    d = draft(due_date="31.12.2026", name="x" * 201)

    assert d.due_date is None
    assert d.name is None
    assert d.description is not None
    assert "Bitiş tarihi anlaşılamadı; elle girin." in d.warnings
    assert "Başlık 200 karakterden uzun olduğu için doldurulmadı." in d.warnings


def test_draftFromEmail_DescriptionOverTheLimitIsDropped():
    d = draft(description="a" * 4001)

    assert d.description is None
    assert "Açıklama 4000 karakterden uzun olduğu için doldurulmadı." in d.warnings


def test_draftFromEmail_BlankFieldsAreNull():
    d = draft(description="  ", due_date="", warnings=["  ", "İmzadan tahmin edildi."])

    assert d.description is None
    assert d.due_date is None
    assert d.warnings == ["İmzadan tahmin edildi."]


def test_draftFromEmail_UnknownTypeOrPriorityIsLeftEmpty():
    d = draft(type="Story", priority="urgent")

    assert d.type is None
    assert d.priority is None
    assert d.name == "Depo stok takip ekranı"  # the rest is kept


# ---- Triage ----

from isdlc_ai.agents.request_agent import OtherRequest, TriageRequest  # noqa: E402

NEW = TriageRequest(
    code="21",
    name="Şoför teslimat ekranı",
    description="Şoförler teslimatı telefondan fotoğraf ve imzayla kapatsın. İletişim: ali@ornek.com",
    type="Unsure",
    priority="High",
)
OTHERS = [
    OtherRequest("14", "Bayi portalı", "Bayiler siparişlerini görsün.", "Active"),
    OtherRequest("19", "Teslimat fotoğrafı", "Teslimatta fotoğraf ve imza alınsın.", "UnderReview"),
]


def triaged(request=NEW, others=OTHERS, **fields):
    base = {"outcome": "ready", "suggested_type": None, "duplicate_of": None, "message": None}
    llm = FakeLlmClient([json.dumps(base | fields, ensure_ascii=False)])
    return RequestAgent(llm).triage(request, others), llm


def test_triage_Ready_WithAWrongType_SuggestsTheType():
    result, _ = triaged(suggested_type="Feature", message="Yeni bir ekran istendiği için tür Özellik olmalı.")

    t = result.triage
    assert (t.outcome, t.suggested_type, t.duplicate_of) == ("ready", "Feature", None)
    assert t.message == "Yeni bir ekran istendiği için tür Özellik olmalı."
    assert result.run.prompt_version == "request/triage.v1"


def test_triage_ReadyWithNothingToSay_IsSilent():
    result, _ = triaged(message="Talep hazır.")

    assert result.triage.message is None
    assert result.triage.suggested_type is None


def test_triage_SameTypeOrUnknownType_IsNotSuggested():
    current = TriageRequest("21", "Hata", "Giriş ekranı açılmıyor.", "Bug")

    same, _ = triaged(request=current, suggested_type="Bug", message="Tür doğru.")
    unknown, _ = triaged(suggested_type="Story", message="Tür Story olmalı.")

    assert same.triage.suggested_type is None and same.triage.message is None
    assert unknown.triage.suggested_type is None and unknown.triage.message is None


def test_triage_MissingInfo_KeepsTheQuestion():
    result, _ = triaged(outcome="missing_info", message="Kaç şoför kullanacak?")

    assert (result.triage.outcome, result.triage.message) == ("missing_info", "Kaç şoför kullanacak?")


def test_triage_MissingInfoWithoutAQuestion_BecomesReady():
    result, _ = triaged(outcome="missing_info", message="  ")

    assert (result.triage.outcome, result.triage.message) == ("ready", None)


def test_triage_Duplicate_PointsAtARequestInTheList():
    result, _ = triaged(outcome="duplicate", duplicate_of="No 19", message="19 da teslimatta fotoğraf ve imza istiyor.")

    assert (result.triage.outcome, result.triage.duplicate_of) == ("duplicate", "19")


def test_triage_DuplicateOfARequestNotInTheList_BecomesReadyAndDropsItsMessage():
    unknown, _ = triaged(outcome="duplicate", duplicate_of="7", message="7 aynı işi istiyor.")
    itself, _ = triaged(outcome="duplicate", duplicate_of="21", message="Kendisi.")

    for result in (unknown, itself):
        assert (result.triage.outcome, result.triage.duplicate_of, result.triage.message) == ("ready", None, None)


def test_triage_SendsTheRequestAndTheOthersWithoutPersonalData():
    _, llm = triaged()

    _, user = llm.calls[0]
    assert "No: 21" in user and "Tür: Unsure" in user and "Öncelik: High" in user
    assert "- No 19 (UnderReview): Teslimat fotoğrafı — Teslimatta fotoğraf ve imza alınsın." in user
    assert "ali@ornek.com" not in user


def test_triage_LongMessageIsCutAndPlaceholderRemoved():
    result, _ = triaged(outcome="missing_info", message="Lütfen [EPOSTA_3] yazın. " + "a" * 600)

    assert "[EPOSTA_3]" not in result.triage.message
    assert len(result.triage.message) <= 501
