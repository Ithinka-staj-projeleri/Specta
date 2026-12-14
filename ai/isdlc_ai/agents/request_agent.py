"""Request agent: fills the new request form from the e-mail a request came with, and triages a new request.

Tasks:
    draft_from_email   title, description (with who sent it), type, priority and due date
    triage             is the new request ready for a decision, is one thing missing, does another request ask the same

The agent never saves anything. The form fills only the fields the person has not filled; the person saves.
A triage is shown on the request; a suggested type is saved only when a person applies it.
"""

import re
from dataclasses import dataclass, field
from datetime import date
from typing import Literal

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

# A triage message is one sentence or one question.
MAX_TRIAGE_MESSAGE = 500
# The request's own text and each other request as the model reads them; the rest is cut.
MAX_TRIAGE_DESCRIPTION = 6000
MAX_OTHER_DESCRIPTION = 300


class TriageLlmOutput(BaseModel):
    outcome: Literal["ready", "missing_info", "duplicate"]
    suggested_type: str | None = Field(default=None, description="Bug, Feature or Discussion")
    duplicate_of: str | None = Field(default=None, description="No of the other request asking the same")
    message: str | None = None


TRIAGE = Task("request.triage", "request/triage.v1", TriageLlmOutput)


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


@dataclass
class TriageRequest:
    code: str
    name: str
    description: str
    type: str  # RequestType name
    priority: str | None = None
    due_date: date | None = None


@dataclass
class OtherRequest:
    code: str
    name: str
    description: str
    status: str  # ProjectStatus name


@dataclass
class Triage:
    outcome: str  # ready, missing_info or duplicate
    suggested_type: str | None
    duplicate_of: str | None
    message: str | None  # null: nothing needs saying


@dataclass
class TriageResult:
    triage: Triage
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

    def triage(self, request: TriageRequest, others: list[OtherRequest]) -> TriageResult:
        lines = [
            "Yeni talep:",
            f"No: {request.code}",
            f"Başlık: {request.name}",
            f"Tür: {request.type}",
        ]
        if request.priority:
            lines.append(f"Öncelik: {request.priority}")
        if request.due_date:
            lines.append(f"Bitiş tarihi: {request.due_date.isoformat()}")
        lines += ["Açıklama:", '"""', _cut(request.description, MAX_TRIAGE_DESCRIPTION) or "(boş)", '"""', ""]
        if others:
            lines.append("Şirketin diğer talepleri:")
            for other in others:
                text = _cut(other.description, MAX_OTHER_DESCRIPTION, one_line=True)
                lines.append(f"- No {other.code} ({other.status}): {other.name}" + (f" — {text}" if text else ""))
        else:
            lines.append("Şirketin diğer talepleri: yok")

        task_run = run_task(self._llm, TRIAGE, "\n".join(lines))
        codes = {other.code for other in others} - {request.code}
        return TriageResult(_checked_triage(task_run.output, request.type, codes), task_run.info)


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


def _cut(value: str | None, limit: int, one_line: bool = False) -> str:
    value = " ".join((value or "").split()) if one_line else (value or "").strip()
    return value if len(value) <= limit else value[:limit].rstrip() + "…"


def _checked_triage(output: TriageLlmOutput, current_type: str, codes: set[str]) -> Triage:
    """Keeps only what the request can take: a type it does not have, a request in the list, one short message."""
    message = (output.message or "").strip()
    message = PLACEHOLDER.sub("", message).strip()
    if len(message) > MAX_TRIAGE_MESSAGE:
        message = message[:MAX_TRIAGE_MESSAGE].rstrip() + "…"

    suggested = (output.suggested_type or "").strip()
    suggested = suggested if suggested in TYPES and suggested != current_type else None

    duplicate_of = re.sub(r"^no\s*", "", (output.duplicate_of or "").strip(), flags=re.IGNORECASE) or None
    outcome = output.outcome
    if (outcome == "duplicate" and (duplicate_of not in codes or not message)) or (
            outcome == "missing_info" and not message):
        # A request that is not in the list is never pointed at; a question is never empty. The message was written for
        # that outcome, so it goes too.
        outcome, message = "ready", ""
    if outcome != "duplicate":
        duplicate_of = None
    if outcome == "ready" and suggested is None:
        message = ""  # nothing needs saying

    return Triage(outcome, suggested, duplicate_of, message or None)
