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
