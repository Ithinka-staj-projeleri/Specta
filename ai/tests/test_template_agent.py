import json

from isdlc_ai.agents.template_agent import MAX_TITLE, FlowStep, TemplateAgent
from isdlc_ai.llm import FakeLlmClient

PROCESS = (
    "Talep e-postayla gelir, İş Analisti talebi kaydeder (ayse.kaya@ornek.com bilgilendirilir). "
    "Ön analiz yapılır, sonra Yazılım Departman Yöneticisi talebi onaylar. Onay gelince teklif hazırlanır ve gönderilir."
)


def answer(**fields):
    base = {
        "name": "Yeni Yazılım Projesi",
        "description": "Gelen yazılım taleplerinin yürütülmesi.",
        "milestones": [
            {"name": "Talep ve Ön Analiz", "description": None},
            {"name": "Teklif", "description": None},
        ],
        "work_items": [
            {"title": "Talebi kaydet", "description": "Sorumlu: İş Analisti. [EPOSTA_1] bilgilendirilir.",
             "milestone_no": 1, "priority": "None", "requires_approval": False, "waits_for": []},
            {"title": "Ön analizi yap", "description": None, "milestone_no": 1, "priority": "High",
             "requires_approval": False, "waits_for": [1]},
            {"title": "Talebi onayla", "description": "Sorumlu: Yazılım Departman Yöneticisi.", "milestone_no": 1,
             "priority": "None", "requires_approval": True, "waits_for": [2]},
            {"title": "Teklifi hazırla ve gönder", "description": None, "milestone_no": 2, "priority": "None",
             "requires_approval": False, "waits_for": [3]},
        ],
        "warnings": [],
    }
    return json.dumps(base | fields, ensure_ascii=False)


def draft(**fields):
    return TemplateAgent(FakeLlmClient([answer(**fields)])).draft_from_text(PROCESS).draft


def test_draftFromText_GivesKeysAndLinksInTheTemplatesShape():
    result = TemplateAgent(FakeLlmClient([answer()])).draft_from_text(PROCESS)

    d = result.draft
    assert d.name == "Yeni Yazılım Projesi"
    assert [(m.key, m.name) for m in d.milestones] == [("m1", "Talep ve Ön Analiz"), ("m2", "Teklif")]
    assert [(w.key, w.milestone_key) for w in d.work_items] == [("w1", "m1"), ("w2", "m1"), ("w3", "m1"), ("w4", "m2")]
    assert d.work_items[1].priority == "High"
    assert d.work_items[2].requires_approval is True
    assert [(l.work_item_key, l.waits_for_key) for l in d.links] == [("w2", "w1"), ("w3", "w2"), ("w4", "w3")]
    assert d.warnings == []
    assert result.run.prompt_version == "template/from_text.v1"


def test_draftFromText_SendsNoPersonalDataToTheModel_AndRestoresIt():
    llm = FakeLlmClient([answer()])

    d = TemplateAgent(llm).draft_from_text(PROCESS).draft

    _, user = llm.calls[0]
    assert "ayse.kaya@ornek.com" not in user
    assert d.work_items[0].description == "Sorumlu: İş Analisti. ayse.kaya@ornek.com bilgilendirilir."


def test_draftFromText_UntitledItem_IsDroppedAndLaterKeysStayInOrder():
    items = json.loads(answer())["work_items"]
    items[1]["title"] = "  "

    d = draft(work_items=items)

    assert [w.title for w in d.work_items] == ["Talebi kaydet", "Talebi onayla", "Teklifi hazırla ve gönder"]
    assert [w.key for w in d.work_items] == ["w1", "w2", "w3"]
    # "Talebi onayla" waited for the dropped item: that link is gone, the others point to the new keys.
    assert [(l.work_item_key, l.waits_for_key) for l in d.links] == [("w3", "w2")]
    assert any("2. görevin başlığı yoktu" in w for w in d.warnings)


def test_draftFromText_LinkForwardOrToItself_IsDroppedWithAWarning():
    items = json.loads(answer())["work_items"]
    items[0]["waits_for"] = [1, 4]  # itself and a later item: a loop in a flow
    items[3]["waits_for"] = [3, 3, 9]  # repeated and unknown

    d = draft(work_items=items)

    assert [(l.work_item_key, l.waits_for_key) for l in d.links] == [("w2", "w1"), ("w3", "w2"), ("w4", "w3")]
    assert any("3 bekleme bağlantısı geçersiz" in w for w in d.warnings)


def test_draftFromText_UnknownMilestoneAndPriority_AreLeftOut():
    items = json.loads(answer())["work_items"]
    items[0]["milestone_no"] = 7
    items[0]["priority"] = "Critical"

    d = draft(work_items=items)

    assert d.work_items[0].milestone_key is None
    assert d.work_items[0].priority == "None"
    assert any("«Talebi kaydet» görevinin aşaması bulunamadı" in w for w in d.warnings)


def test_draftFromText_LongTitle_IsCutToTheTemplatesLimit():
    items = json.loads(answer())["work_items"]
    items[0]["title"] = "a" * (MAX_TITLE + 50)

    d = draft(work_items=items)

    assert len(d.work_items[0].title) == MAX_TITLE


def test_draftFromText_NotAProcess_GivesAnEmptyDraftWithTheModelsWarning():
    d = draft(name=None, description=None, milestones=[], work_items=[],
              warnings=["Metin bir iş akışı anlatmıyor."])

    assert d.milestones == [] and d.work_items == [] and d.links == []
    assert d.warnings == ["Metin bir iş akışı anlatmıyor."]


# ---- group: milestones for a flow read from a diagram ----

STEPS = [
    FlowStep("w1", "Kullanıcı sorun bildirir"),
    FlowStep("w2", "Çözüm bulundu mu?", is_decision=True),
    FlowStep("w3", "Kullanıcı onayı alınır"),
]


def grouped(milestones, items, warnings=()):
    return json.dumps({"milestones": milestones, "items": items, "warnings": list(warnings)}, ensure_ascii=False)


def test_group_GivesMilestoneKeysAndKeepsTheStepsKeys():
    llm = FakeLlmClient([grouped(
        [{"name": "Bildirim"}, {"name": "Çözüm"}],
        [{"no": 1, "milestone_no": 1}, {"no": 2, "milestone_no": 2}, {"no": 3, "milestone_no": 2, "requires_approval": True}],
    )])

    result = TemplateAgent(llm).group("IT Destek", STEPS)

    assert [(m.key, m.name) for m in result.milestones] == [("m1", "Bildirim"), ("m2", "Çözüm")]
    assert [(a.work_item_key, a.milestone_key, a.requires_approval) for a in result.assignments] == [
        ("w1", "m1", False), ("w2", "m2", False), ("w3", "m2", True)]
    assert result.warnings == []
    assert result.run.task == "template.group"
    sent = llm.calls[0][1]
    assert "Akış: IT Destek" in sent
    assert "2. ◇ Karar: Çözüm bulundu mu?" in sent


def test_group_UnknownOrRepeatedStepAndMilestone_AreLeftOutAndMissingStepsWarned():
    llm = FakeLlmClient([grouped(
        [{"name": "Tek"}],
        [{"no": 1, "milestone_no": 1}, {"no": 1, "milestone_no": 1}, {"no": 9, "milestone_no": 1}, {"no": 2, "milestone_no": 5}],
    )])

    result = TemplateAgent(llm).group("IT Destek", STEPS)

    assert [(a.work_item_key, a.milestone_key) for a in result.assignments] == [("w1", "m1"), ("w2", None)]
    assert result.warnings == ["1 adım bir aşamaya konmadı; düzenleyicide aşamasız görünür."]
