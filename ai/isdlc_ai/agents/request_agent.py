"""Request agent: fills the new request form from the e-mail a request came with.

Task:
    draft_from_email   title, description (with who sent it), type, priority and due date

The agent never saves anything. The form fills only the fields the person has not filled; the person saves.
"""

from dataclasses import dataclass, field
from datetime import date

from pydantic import BaseModel, Field

from isdlc_ai.agents.base import RunInfo, Task, run_task, weekday_tr
from isdlc_ai.llm import LlmClient
from isdlc_ai.masking import PLACEHOLDER

# The request form's limits (docs/projects-api.md); a longer value is dropped, not cut.
MAX_NAME = 200
MAX_TEXT = 4000

# The form's choices (RequestType, ProjectPriority); anything else is left empty.
TYPES = ("Bug", "Discussion", "Feature")
PRIORITIES = ("Low", "Medium", "High", "Urgent")


class RequestLlmOutput(BaseModel):
    name: str | None = None
    description: str | None = None
    type: str | None = Field(default=None, description="Bug, Discussion or Feature")
    priority: str | None = Field(default=None, description="Low, Medium, High or Urgent")
    due_date: str | None = Field(default=None, description="YYYY-MM-DD")
    warnings: list[str] = Field(default_factory=list)


FROM_EMAIL = Task("request.from_email", "request/from_email.v2", RequestLlmOutput)


@dataclass
class RequestDraft:
    name: str | None = None
    description: str | None = None
    type: str | None = None
    priority: str | None = None
    due_date: date | None = None
    warnings: list[str] = field(default_factory=list)


@dataclass
class RequestDraftResult:
    draft: RequestDraft
    run: RunInfo


class RequestAgent:
    def __init__(self, llm: LlmClient):
        self._llm = llm

    def draft_from_email(self, email_text: str, today: date) -> RequestDraftResult:
        message = "\n".join([
            f"Bugünün tarihi: {today.isoformat()} ({weekday_tr(today)})",
            "",
            "Talep e-postası:",
            '"""',
            email_text.strip(),
            '"""',
        ])
        task_run = run_task(self._llm, FROM_EMAIL, message)
        return RequestDraftResult(_checked(task_run.output), task_run.info)


def _checked(output: RequestLlmOutput) -> RequestDraft:
    """Keeps what the form can take; every dropped value becomes a warning so the person knows to look."""
    warnings = [w.strip() for w in output.warnings if w and w.strip()]

    def text(value: str | None, limit: int, label: str) -> str | None:
        value = (value or "").strip()
        if not value:
            return None
        if len(value) > limit:
            warnings.append(f"{label} {limit} karakterden uzun olduğu için doldurulmadı.")
            return None
        return value

    description = text(output.description, MAX_TEXT, "Açıklama")
    if description is not None and PLACEHOLDER.search(description):
        # A placeholder left after unmasking was made up by the model; the description must not carry one.
        description = PLACEHOLDER.sub("", description).strip() or None
        warnings.append("Açıklamadaki iletişim bilgisi çıkarıldı; gerekirse elle ekleyin.")

    due_date = None
    if output.due_date and output.due_date.strip():
        try:
            due_date = date.fromisoformat(output.due_date.strip())
        except ValueError:
            warnings.append("Bitiş tarihi anlaşılamadı; elle girin.")

    def choice(value: str | None, allowed: tuple[str, ...]) -> str | None:
        value = (value or "").strip()
        return value if value in allowed else None

    return RequestDraft(
        name=text(output.name, MAX_NAME, "Başlık"),
        description=description,
        type=choice(output.type, TYPES),
        priority=choice(output.priority, PRIORITIES),
        due_date=due_date,
        warnings=warnings,
    )
