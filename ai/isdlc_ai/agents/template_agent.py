"""Template agent: turns a company's process text (a flow, a process document) into a project template draft.

Tasks:
    draft_from_text   milestones, work items in order, which item waits for which; a name and description
    group             milestones and approvals for a flow whose steps and order come from a diagram (.eddx): the steps
                      stay as they are, only their milestone and approval are suggested

The agent never saves anything. The template editor shows the draft; the company administrator checks and saves it.
The model numbers items and milestones; keys (m1, w1...) are given here so the draft matches the template's shape
(docs/work-items.md → ProjectTemplate).
"""

from dataclasses import dataclass, field

from pydantic import BaseModel, Field

from isdlc_ai.agents.base import RunInfo, Task, run_task
from isdlc_ai.llm import LlmClient

PRIORITIES = {"None", "Urgent", "High", "Medium", "Low"}

# The template's limits (backend ProjectTemplateDtos); counts keep a runaway answer out of the editor.
MAX_NAME = 200
MAX_TITLE = 300
MAX_TEXT = 2000
MAX_MILESTONES = 30
MAX_WORK_ITEMS = 200


class TemplateLlmMilestone(BaseModel):
    name: str = ""
    description: str | None = None


class TemplateLlmWorkItem(BaseModel):
    title: str = ""
    description: str | None = None
    milestone_no: int | None = Field(default=None, description="1-based number of the item's milestone")
    priority: str = Field(default="None", description="One of: None, Urgent, High, Medium, Low")
    requires_approval: bool = False
    waits_for: list[int] = Field(default_factory=list, description="1-based numbers of earlier items this one waits for")


class TemplateLlmOutput(BaseModel):
    name: str | None = None
    description: str | None = None
    milestones: list[TemplateLlmMilestone] = Field(default_factory=list)
    work_items: list[TemplateLlmWorkItem] = Field(default_factory=list)
    warnings: list[str] = Field(default_factory=list)


FROM_TEXT = Task("template.from_text", "template/from_text.v1", TemplateLlmOutput)

# A flow from a diagram can be large (the biggest company page has about 300 steps); the editor takes it all.
MAX_GROUP_ITEMS = 500
MAX_GROUP_MILESTONES = 10


class GroupLlmItem(BaseModel):
    no: int = Field(description="1-based number of the step in the list")
    milestone_no: int | None = Field(default=None, description="1-based number of the step's milestone")
    requires_approval: bool = False


class GroupLlmOutput(BaseModel):
    milestones: list[TemplateLlmMilestone] = Field(default_factory=list)
    items: list[GroupLlmItem] = Field(default_factory=list)
    warnings: list[str] = Field(default_factory=list)


GROUP = Task("template.group", "template/group.v1", GroupLlmOutput)


@dataclass
class TemplateMilestone:
    key: str
    name: str
    description: str | None = None


@dataclass
class TemplateWorkItem:
    key: str
    milestone_key: str | None
    title: str
    description: str | None = None
    priority: str = "None"
    requires_approval: bool = False


@dataclass
class TemplateLink:
    work_item_key: str
    waits_for_key: str


@dataclass
class TemplateDraft:
    name: str | None = None
    description: str | None = None
    milestones: list[TemplateMilestone] = field(default_factory=list)
    work_items: list[TemplateWorkItem] = field(default_factory=list)
    links: list[TemplateLink] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)


@dataclass
class TemplateDraftResult:
    draft: TemplateDraft
    run: RunInfo


@dataclass
class FlowStep:
    key: str
    title: str
    is_decision: bool = False


@dataclass
class StepAssignment:
    work_item_key: str
    milestone_key: str | None
    requires_approval: bool


@dataclass
class TemplateGroupResult:
    milestones: list[TemplateMilestone]
    assignments: list[StepAssignment]
    warnings: list[str]
    run: RunInfo


class TemplateAgent:
    def __init__(self, llm: LlmClient):
        self._llm = llm

    def draft_from_text(self, source_text: str) -> TemplateDraftResult:
        message = "\n".join(["Şirketin iş akışı / süreç metni:", '"""', source_text.strip(), '"""'])
        task_run = run_task(self._llm, FROM_TEXT, message)
        return TemplateDraftResult(_checked(task_run.output), task_run.info)


    def group(self, flow_name: str, steps: list[FlowStep]) -> TemplateGroupResult:
        lines = [f"Akış: {flow_name.strip() or 'Adsız akış'}", "", "Adımlar (sırasıyla):"]
        for number, step in enumerate(steps, start=1):
            mark = "◇ Karar: " if step.is_decision else ""
            lines.append(f"{number}. {mark}{step.title.strip()}")
        task_run = run_task(self._llm, GROUP, "\n".join(lines))
        return _checked_group(task_run.output, steps, task_run.info)


def _checked_group(output: GroupLlmOutput, steps: list[FlowStep], run: RunInfo) -> TemplateGroupResult:
    """Only the given steps, each once; a step the model skipped keeps no milestone and its own approval."""
    warnings = [w.strip() for w in output.warnings if w and w.strip()]

    milestones: list[TemplateMilestone] = []
    milestone_key_of: dict[int, str] = {}
    for number, source in enumerate(output.milestones[:MAX_GROUP_MILESTONES], start=1):
        name = (source.name or "").strip()[:MAX_NAME].rstrip()
        if not name:
            continue
        key = f"m{len(milestones) + 1}"
        description = (source.description or "").strip()[:MAX_TEXT].rstrip() or None
        milestones.append(TemplateMilestone(key, name, description))
        milestone_key_of[number] = key

    assignments: list[StepAssignment] = []
    seen: set[int] = set()
    for item in output.items:
        if not 1 <= item.no <= len(steps) or item.no in seen:
            continue
        seen.add(item.no)
        milestone_key = milestone_key_of.get(item.milestone_no) if item.milestone_no is not None else None
        assignments.append(StepAssignment(steps[item.no - 1].key, milestone_key, item.requires_approval))

    missing = len(steps) - len(seen)
    if missing:
        warnings.append(f"{missing} adım bir aşamaya konmadı; düzenleyicide aşamasız görünür.")
    return TemplateGroupResult(milestones, assignments, warnings, run)


def _checked(output: TemplateLlmOutput) -> TemplateDraft:
    """Keeps what the template can take; every dropped value becomes a warning so the person knows to look."""
    warnings = [w.strip() for w in output.warnings if w and w.strip()]

    def text(value: str | None, limit: int) -> str | None:
        value = (value or "").strip()
        return value[:limit].rstrip() if value else None

    milestones: list[TemplateMilestone] = []
    milestone_key_of: dict[int, str] = {}  # the model's number -> key
    for number, source in enumerate(output.milestones[:MAX_MILESTONES], start=1):
        name = text(source.name, MAX_NAME)
        if name is None:
            warnings.append(f"{number}. aşamanın adı yoktu; aşama alınmadı.")
            continue
        key = f"m{len(milestones) + 1}"
        milestones.append(TemplateMilestone(key, name, text(source.description, MAX_TEXT)))
        milestone_key_of[number] = key
    if len(output.milestones) > MAX_MILESTONES:
        warnings.append(f"En fazla {MAX_MILESTONES} aşama alındı; metni bölerek deneyin.")

    items: list[TemplateWorkItem] = []
    item_key_of: dict[int, str] = {}
    waits: list[tuple[int, list[int]]] = []
    for number, source in enumerate(output.work_items[:MAX_WORK_ITEMS], start=1):
        title = text(source.title, MAX_TITLE)
        if title is None:
            warnings.append(f"{number}. görevin başlığı yoktu; görev alınmadı.")
            continue

        milestone_key = None
        if source.milestone_no is not None:
            milestone_key = milestone_key_of.get(source.milestone_no)
            if milestone_key is None:
                warnings.append(f"«{title}» görevinin aşaması bulunamadı; görev aşamasız eklendi.")

        priority = source.priority.strip() if source.priority else "None"
        if priority not in PRIORITIES:
            priority = "None"

        key = f"w{len(items) + 1}"
        items.append(TemplateWorkItem(
            key, milestone_key, title, text(source.description, MAX_TEXT), priority, source.requires_approval))
        item_key_of[number] = key
        waits.append((number, source.waits_for))
    if len(output.work_items) > MAX_WORK_ITEMS:
        warnings.append(f"En fazla {MAX_WORK_ITEMS} görev alındı; metni bölerek deneyin.")

    # Only earlier items: the order of the list is the flow's order, so a link backwards would be a loop.
    links: list[TemplateLink] = []
    seen: set[tuple[str, str]] = set()
    dropped = 0
    for number, waits_for in waits:
        for target in waits_for:
            if target >= number or target not in item_key_of:
                dropped += 1
                continue
            pair = (item_key_of[number], item_key_of[target])
            if pair not in seen:
                seen.add(pair)
                links.append(TemplateLink(*pair))
    if dropped:
        warnings.append(f"{dropped} bekleme bağlantısı geçersiz olduğu için alınmadı; sırayı kontrol edin.")

    return TemplateDraft(
        name=text(output.name, MAX_NAME),
        description=text(output.description, MAX_TEXT),
        milestones=milestones,
        work_items=items,
        links=links,
        warnings=warnings,
    )
