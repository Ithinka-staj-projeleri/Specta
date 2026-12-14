"""HTTP service around the agents, called only by the ISDLC backend (never by the browser).

    uvicorn isdlc_ai.server:app --port 8000

Endpoints:
    GET  /health                    is the service up, is a model configured
    POST /v1/meeting/suggestions    open issues and a minutes draft (type, participants, agenda, summary, next steps) from meeting notes
    POST /v1/risk/suggestions       risks found in a text, scored and with a preventive action (nothing is saved)
    POST /v1/risk/assessment        probability, impact and preventive action for one risk a person typed
    POST /v1/request/draft          the request form filled from the e-mail the request came with
    POST /v1/request/triage         is a new request ready for a decision, is one thing missing, is it a duplicate
    POST /v1/template/draft         a project template (milestones, work items, links) from a company's process text
    POST /v1/template/group         milestones and approvals for a flow read from a diagram (.eddx); steps stay as given
    POST /v1/meeting/transcribe     a meeting recording (raw bytes) as text, on this machine (needs requirements-audio.txt)
    POST /v1/knowledge/documents    a company document split into passages and indexed for the knowledge base
    DELETE /v1/knowledge/tenants/{tenantId}/documents/{documentId}   a document taken out of the knowledge base
    POST /v1/knowledge/ask          an answer from the company's indexed documents, with the passages it used
    POST /v1/chat/reply             the assistant's answer in a Mesajlar conversation (messages, project, Bilgi Bankası)

The backend checks the user and the project, then sends only what the agent needs. The agent never
calls the ISDLC API or the database in this flow; the person reviews the suggestions in the form.
The knowledge base keeps its own search index in Qdrant (isdlc_ai/knowledge.py); the backend owns the documents.
When AGENT_SERVICE_KEY is set, every request must carry it in the X-Agent-Key header.
"""

import hmac
import logging
import os
import re
import tempfile
from collections.abc import Callable
from datetime import date
from pathlib import Path
from typing import TypeVar

from fastapi import Depends, FastAPI, Header, HTTPException, Request
from fastapi.concurrency import run_in_threadpool
from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel

from isdlc_ai import knowledge as knowledge_base
from isdlc_ai.agents.base import AgentOutputError, RunInfo
from isdlc_ai.agents.chat_agent import ChatAgent, ChatMessage
from isdlc_ai.agents.knowledge_agent import KnowledgeAgent
from isdlc_ai.agents.meeting_agent import MeetingAgent, MeetingInput
from isdlc_ai.agents.request_agent import OtherRequest, RequestAgent, TriageRequest
from isdlc_ai.agents.risk_agent import RiskAgent, RiskInput
from isdlc_ai.agents.template_agent import MAX_GROUP_ITEMS, FlowStep, TemplateAgent
from isdlc_ai.config import Settings, load_settings
from isdlc_ai.knowledge import KnowledgeError, KnowledgeStore
from isdlc_ai.llm import GeminiClient, LlmClient, LlmError
from isdlc_ai.transcription import Transcriber, TranscriptionError, available as transcription_available

logger = logging.getLogger("isdlc_ai.server")

MAX_NOTES = 20_000
# Meeting notes may be a whole recording's transcript: about an hour of talk.
MAX_MEETING_NOTES = 100_000
MAX_RECORDING_BYTES = 500 * 1024 * 1024
# A process document read from a file can be long: about 25 pages.
MAX_TEMPLATE_SOURCE = 50_000
MAX_QUESTION = 2000
# Passages sent to the model with a question: enough for an answer that spans a few places, few enough to stay cheap.
KNOWLEDGE_PASSAGES = 6
# A Mesajlar conversation: the backend sends at most its last 20 messages and the project as text (docs/chat.md → 2).
MAX_CHAT_MESSAGES = 20
MAX_CHAT_MESSAGE = 8000
MAX_PROJECT_CONTEXT = 30_000
CHAT_PASSAGES = 4
_MENTION = re.compile(r"@as[iıİI]stan", re.IGNORECASE)
T = TypeVar("T")


class CamelModel(BaseModel):
    """JSON in camelCase, like the ISDLC API."""

    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


class MeetingSuggestionsRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)  # the company's model; empty: the service default
    project_code: str = Field(min_length=1, max_length=50)
    meeting_date: date
    notes: str = Field(min_length=1, max_length=MAX_MEETING_NOTES)
    current_step: str | None = Field(default=None, max_length=1000)


class SuggestedItem(CamelModel):
    type: str
    title: str
    description: str | None
    owner_name: str | None
    due_date: date | None
    evidence: str
    warnings: list[str]


class RunDto(CamelModel):
    task: str
    prompt_version: str
    model_name: str
    masked_count: int
    input_tokens: int | None
    output_tokens: int | None


class UsageDto(CamelModel):
    """What one request used, for the company's usage record (AiUsage in the backend)."""

    model: str  # the model that answered (a fallback one when the chosen model was busy)
    input_tokens: int | None = None
    output_tokens: int | None = None
    audio_seconds: int | None = None  # only for a recording


class ModelsResponse(CamelModel):
    models: list[str]  # text models this service can use, for the company's choice
    default_model: str | None


class ParticipantDto(CamelModel):
    name: str
    role: str | None


class MinutesDraft(CamelModel):
    type: str  # MeetingType value
    type_reason: str | None
    participants: list[ParticipantDto]  # in the order the notes give them; role only when the notes say it
    agenda: str  # one "- " line per topic
    summary: str | None
    next_steps: str | None  # one "- " line per step
    warnings: list[str]


class MeetingSuggestionsResponse(CamelModel):
    summary: str
    items: list[SuggestedItem]
    # Items the model returned that did not pass validation; not shown, only counted.
    invalid_count: int
    run: RunDto
    # Type, participants, agenda, summary and next steps for the minutes form; null when that task failed
    # (the items above still count).
    minutes: MinutesDraft | None = None
    minutes_run: RunDto | None = None
    usage: UsageDto | None = None


class RiskSuggestionsRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    project_code: str = Field(min_length=1, max_length=50)
    source_text: str = Field(min_length=1, max_length=MAX_NOTES)
    current_step: str | None = Field(default=None, max_length=1000)
    # The company's active risk categories; the model picks one of them.
    categories: list[str] = Field(default_factory=list, max_length=100)


class SuggestedRisk(CamelModel):
    title: str
    description: str | None
    category: str | None  # one of the categories sent, or null when none fits
    probability: int | None  # null when the model did not score it (see warnings)
    impact: int | None
    assessment_reason: str | None
    mitigation: str | None
    evidence: str | None
    warnings: list[str]


class RiskSuggestionsResponse(CamelModel):
    items: list[SuggestedRisk]
    invalid_count: int
    runs: list[RunDto]  # identify, assess, mitigate (only identify when no risk was found)
    usage: UsageDto | None = None


class RiskAssessmentRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    project_code: str = Field(min_length=1, max_length=50)
    title: str = Field(min_length=1, max_length=300)
    description: str | None = Field(default=None, max_length=2000)
    current_step: str | None = Field(default=None, max_length=1000)


class RiskAssessmentResponse(CamelModel):
    probability: int | None
    impact: int | None
    assessment_reason: str | None
    mitigation: str | None
    warnings: list[str]
    runs: list[RunDto]  # assess, mitigate
    usage: UsageDto | None = None


class RequestDraftRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    email_text: str = Field(min_length=1, max_length=MAX_NOTES)
    today: date  # relative dates ("yıl sonuna kadar") are worked out from the e-mail's date, or from today


class RequestDraftResponse(CamelModel):
    # Every field is null when the e-mail does not say it.
    name: str | None
    description: str | None  # ends with "Talep eden: …" when the e-mail says who sent it
    type: str | None  # Bug, Discussion or Feature
    priority: str | None  # Low, Medium, High or Urgent
    due_date: date | None
    warnings: list[str]
    run: RunDto
    usage: UsageDto | None = None


# Other requests sent with a triage: the company's newest ones that are still open.
MAX_TRIAGE_OTHERS = 100


class TriageRequestDto(CamelModel):
    code: str = Field(min_length=1, max_length=50)
    name: str = Field(min_length=1, max_length=200)
    description: str = Field(default="", max_length=MAX_NOTES)
    type: str = Field(pattern="^(Unsure|Bug|Discussion|Feature)$")
    priority: str | None = Field(default=None, max_length=20)
    due_date: date | None = None


class TriageOtherDto(CamelModel):
    code: str = Field(min_length=1, max_length=50)
    name: str = Field(min_length=1, max_length=200)
    description: str = Field(default="", max_length=MAX_NOTES)
    status: str = Field(max_length=30)


class RequestTriageRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    request: TriageRequestDto
    others: list[TriageOtherDto] = Field(default_factory=list, max_length=MAX_TRIAGE_OTHERS)


class RequestTriageResponse(CamelModel):
    outcome: str  # ready, missing_info or duplicate
    suggested_type: str | None  # Bug, Discussion or Feature; never the request's current type
    duplicate_of: str | None  # the code of one of the others; only with duplicate
    message: str | None  # null: nothing needs saying
    run: RunDto
    usage: UsageDto | None = None


class TemplateDraftRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    source_text: str = Field(min_length=1, max_length=MAX_TEMPLATE_SOURCE)


class TemplateMilestoneDto(CamelModel):
    key: str
    name: str
    description: str | None


class TemplateWorkItemDto(CamelModel):
    key: str
    milestone_key: str | None
    title: str
    description: str | None
    priority: str  # WorkItemPriority value
    requires_approval: bool


class TemplateLinkDto(CamelModel):
    work_item_key: str  # waits for
    waits_for_key: str


class TemplateDraftResponse(CamelModel):
    # The template editor's shape; keys are valid only inside the draft.
    name: str | None
    description: str | None
    milestones: list[TemplateMilestoneDto]
    work_items: list[TemplateWorkItemDto]
    links: list[TemplateLinkDto]
    warnings: list[str]
    run: RunDto
    usage: UsageDto | None = None


class TemplateGroupItemDto(CamelModel):
    key: str = Field(min_length=1, max_length=20)
    title: str = Field(min_length=1, max_length=300)
    is_decision: bool = False


class TemplateGroupRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    flow_name: str = Field(default="", max_length=200)
    items: list[TemplateGroupItemDto] = Field(min_length=1, max_length=MAX_GROUP_ITEMS)  # in the flow's order


class TemplateGroupAssignmentDto(CamelModel):
    work_item_key: str
    milestone_key: str | None
    requires_approval: bool


class TemplateGroupResponse(CamelModel):
    milestones: list[TemplateMilestoneDto]
    assignments: list[TemplateGroupAssignmentDto]  # steps the model skipped are not listed
    warnings: list[str]
    run: RunDto
    usage: UsageDto | None = None


class TranscriptResponse(CamelModel):
    text: str  # one segment (about a sentence) per line
    duration_seconds: int
    language: str
    truncated: bool  # cut at MAX_MEETING_NOTES so it fits the minutes assistant
    model_name: str
    usage: UsageDto | None = None


class KnowledgeDocumentRequest(CamelModel):
    tenant_id: int = Field(gt=0)  # the signed-in user's company, set by the backend
    document_id: int = Field(gt=0)
    title: str = Field(min_length=1, max_length=300)
    text: str = Field(min_length=1, max_length=knowledge_base.MAX_TEXT)


class KnowledgeDocumentResponse(CamelModel):
    chunk_count: int
    embedding_model: str


class KnowledgeAskRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    tenant_id: int = Field(gt=0)
    question: str = Field(min_length=1, max_length=MAX_QUESTION)


class KnowledgeSourceDto(CamelModel):
    document_id: int
    chunk_index: int
    text: str  # the passage itself, so the person can check the answer
    score: float


class KnowledgeAskResponse(CamelModel):
    found: bool  # false: the documents do not answer it (then answer is null)
    answer: str | None
    sources: list[KnowledgeSourceDto]  # the passages the answer used, most important first
    warnings: list[str]
    run: RunDto | None  # null when no passage was close enough and the model was not called
    usage: UsageDto | None = None


class ChatMessageDto(CamelModel):
    author: str = Field(min_length=1, max_length=200)
    is_assistant: bool = False
    text: str = Field(min_length=1, max_length=MAX_CHAT_MESSAGE)


class ChatReplyRequest(CamelModel):
    model: str | None = Field(default=None, max_length=100)
    tenant_id: int = Field(gt=0)  # the signed-in user's company, set by the backend
    messages: list[ChatMessageDto] = Field(min_length=1, max_length=MAX_CHAT_MESSAGES)  # oldest first
    project_context: str | None = Field(default=None, max_length=MAX_PROJECT_CONTEXT)
    use_knowledge: bool = False  # look in the company's Bilgi Bankası for the latest message


class ChatReplyResponse(CamelModel):
    answer: str
    sources: list[KnowledgeSourceDto]  # the Bilgi Bankası passages the answer used, most important first
    warnings: list[str]
    run: RunDto
    usage: UsageDto | None = None


def create_app(
    settings: Settings | None = None,
    llm_factory: Callable[[str | None], LlmClient] | None = None,
    transcriber: Transcriber | None = None,
    model_lister: Callable[[], list[str]] | None = None,
    knowledge: KnowledgeStore | None = None,
) -> FastAPI:
    """llm_factory (called with the requested model), transcriber, model_lister and knowledge let tests use fakes."""
    settings = settings or load_settings()
    model_configured = bool(settings.gemini_api_key and settings.gemini_model)
    if transcriber is None and transcription_available():
        transcriber = Transcriber(settings.whisper_model, settings.whisper_device, settings.whisper_compute_type)
    if knowledge is None and settings.qdrant_url and knowledge_base.available(settings.knowledge_embedding_model):
        from qdrant_client import QdrantClient

        knowledge = KnowledgeStore(
            QdrantClient(url=settings.qdrant_url, api_key=settings.qdrant_api_key),
            knowledge_base.make_embedder(settings.knowledge_embedding_model, settings.knowledge_model_cache),
        )

    def default_llm(model: str | None) -> LlmClient:
        """The company's model first, then the service default, then GEMINI_FALLBACK_MODELS."""
        if not model_configured:
            raise HTTPException(503, "Yapay zekâ modeli yapılandırılmamış (GEMINI_API_KEY, GEMINI_MODEL).")
        return GeminiClient(
            settings.gemini_api_key,
            model or settings.gemini_model,
            fallback_models=list(dict.fromkeys([settings.gemini_model, *settings.gemini_fallback_models])),
        )

    make_llm = llm_factory or default_llm

    def default_models() -> list[str]:
        if not model_configured:
            return []
        return GeminiClient(settings.gemini_api_key, settings.gemini_model).list_text_models()

    list_models = model_lister or default_models

    def check_key(x_agent_key: str | None = Header(default=None)) -> None:
        expected = settings.agent_service_key
        if expected and not (x_agent_key and hmac.compare_digest(x_agent_key, expected)):
            raise HTTPException(401, "Geçersiz servis anahtarı.")

    app = FastAPI(title="ISDLC AI agents", version="1")

    @app.get("/health")
    def health() -> dict:
        return {
            "status": "ok",
            "modelConfigured": model_configured or llm_factory is not None,
            "transcriptionAvailable": transcriber is not None,
            "knowledgeAvailable": knowledge is not None,
        }

    @app.get(
        "/v1/models",
        response_model=ModelsResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def models() -> ModelsResponse:
        """The text models a company can choose in Şirket Ayarları. Empty when no model is configured."""
        try:
            names = list_models()
        except LlmError as error:
            logger.warning("Model list failed: %s (code %s)", error, error.code)
            raise HTTPException(503, _llm_error_message(error.code)) from error
        return ModelsResponse(models=names, default_model=settings.gemini_model)

    @app.post(
        "/v1/meeting/suggestions",
        response_model=MeetingSuggestionsResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def meeting_suggestions(request: MeetingSuggestionsRequest) -> MeetingSuggestionsResponse:
        agent = MeetingAgent(make_llm(request.model))
        meeting = MeetingInput(
            project_code=request.project_code,
            meeting_date=request.meeting_date,
            notes=request.notes,
            current_step=request.current_step,
        )
        result = _run(lambda: agent.suggest_open_issues(meeting))

        # The minutes draft is a help on top: when it fails, the decisions and actions are still returned.
        minutes, minutes_run = None, None
        runs = [result.run]
        try:
            draft = agent.draft_minutes(meeting)
            minutes_run = _run_dto(draft.run)
            runs.append(draft.run)
            if draft.minutes is not None:
                minutes = MinutesDraft(
                    type=draft.minutes.type.value,
                    type_reason=draft.minutes.type_reason,
                    participants=[ParticipantDto(name=p.name, role=p.role) for p in draft.minutes.participants],
                    agenda=draft.minutes.agenda,
                    summary=draft.minutes.summary,
                    next_steps=draft.minutes.next_steps,
                    warnings=draft.warnings,
                )
            else:
                logger.info("Minutes draft not usable: %s", draft.invalid_reason)
        except (LlmError, AgentOutputError) as error:
            logger.warning("Minutes draft failed, returning the open issues only: %s", error)

        return MeetingSuggestionsResponse(
            minutes=minutes,
            minutes_run=minutes_run,
            summary=result.summary,
            items=[
                SuggestedItem(
                    type=s.item.type.value,
                    title=s.item.title,
                    description=s.item.description,
                    owner_name=s.item.owner_name,
                    due_date=s.item.due_date,
                    evidence=s.item.evidence,
                    warnings=s.warnings,
                )
                for s in result.suggestions
            ],
            invalid_count=len(result.invalid),
            run=_run_dto(result.run),
            usage=_usage(runs),
        )

    @app.post(
        "/v1/risk/suggestions",
        response_model=RiskSuggestionsResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def risk_suggestions(request: RiskSuggestionsRequest) -> RiskSuggestionsResponse:
        agent = RiskAgent(make_llm(request.model))
        source = RiskInput(
            project_code=request.project_code,
            source_text=request.source_text,
            current_step=request.current_step,
            categories=[name.strip() for name in request.categories if name.strip()][:100],
        )
        result = _run(lambda: agent.run(source))

        return RiskSuggestionsResponse(
            items=[
                SuggestedRisk(
                    title=item.risk.title,
                    description=item.risk.description,
                    category=item.risk.category,
                    probability=item.risk.probability,
                    impact=item.risk.impact,
                    assessment_reason=item.risk.assessment_reason,
                    mitigation=item.risk.mitigation,
                    evidence=item.risk.evidence,
                    warnings=item.warnings,
                )
                for item in result.items
            ],
            invalid_count=len(result.invalid),
            runs=[_run_dto(run) for run in result.runs],
            usage=_usage(result.runs),
        )

    @app.post(
        "/v1/risk/assessment",
        response_model=RiskAssessmentResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def risk_assessment(request: RiskAssessmentRequest) -> RiskAssessmentResponse:
        agent = RiskAgent(make_llm(request.model))
        result = RiskAgent.from_risk(request.project_code, request.title, request.description, request.current_step)
        _run(lambda: agent.mitigate(agent.assess(result)))

        item = result.items[0]
        return RiskAssessmentResponse(
            probability=item.risk.probability,
            impact=item.risk.impact,
            assessment_reason=item.risk.assessment_reason,
            mitigation=item.risk.mitigation,
            warnings=item.warnings,
            runs=[_run_dto(run) for run in result.runs],
            usage=_usage(result.runs),
        )

    @app.post(
        "/v1/request/draft",
        response_model=RequestDraftResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def request_draft(request: RequestDraftRequest) -> RequestDraftResponse:
        agent = RequestAgent(make_llm(request.model))
        result = _run(lambda: agent.draft_from_email(request.email_text, request.today))

        draft = result.draft
        return RequestDraftResponse(
            name=draft.name,
            description=draft.description,
            type=draft.type,
            priority=draft.priority,
            due_date=draft.due_date,
            warnings=draft.warnings,
            run=_run_dto(result.run),
            usage=_usage([result.run]),
        )

    @app.post(
        "/v1/request/triage",
        response_model=RequestTriageResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def request_triage(request: RequestTriageRequest) -> RequestTriageResponse:
        agent = RequestAgent(make_llm(request.model))
        own = request.request
        result = _run(lambda: agent.triage(
            TriageRequest(own.code, own.name, own.description, own.type, own.priority, own.due_date),
            [OtherRequest(o.code, o.name, o.description, o.status) for o in request.others],
        ))

        triage = result.triage
        return RequestTriageResponse(
            outcome=triage.outcome,
            suggested_type=triage.suggested_type,
            duplicate_of=triage.duplicate_of,
            message=triage.message,
            run=_run_dto(result.run),
            usage=_usage([result.run]),
        )

    @app.post(
        "/v1/template/draft",
        response_model=TemplateDraftResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def template_draft(request: TemplateDraftRequest) -> TemplateDraftResponse:
        agent = TemplateAgent(make_llm(request.model))
        result = _run(lambda: agent.draft_from_text(request.source_text))

        draft = result.draft
        return TemplateDraftResponse(
            name=draft.name,
            description=draft.description,
            milestones=[TemplateMilestoneDto(key=m.key, name=m.name, description=m.description) for m in draft.milestones],
            work_items=[
                TemplateWorkItemDto(
                    key=w.key,
                    milestone_key=w.milestone_key,
                    title=w.title,
                    description=w.description,
                    priority=w.priority,
                    requires_approval=w.requires_approval,
                )
                for w in draft.work_items
            ],
            links=[TemplateLinkDto(work_item_key=l.work_item_key, waits_for_key=l.waits_for_key) for l in draft.links],
            warnings=draft.warnings,
            run=_run_dto(result.run),
            usage=_usage([result.run]),
        )

    @app.post(
        "/v1/template/group",
        response_model=TemplateGroupResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def template_group(request: TemplateGroupRequest) -> TemplateGroupResponse:
        agent = TemplateAgent(make_llm(request.model))
        steps = [FlowStep(i.key, i.title, i.is_decision) for i in request.items]
        result = _run(lambda: agent.group(request.flow_name, steps))
        return TemplateGroupResponse(
            milestones=[TemplateMilestoneDto(key=m.key, name=m.name, description=m.description) for m in result.milestones],
            assignments=[
                TemplateGroupAssignmentDto(
                    work_item_key=a.work_item_key, milestone_key=a.milestone_key, requires_approval=a.requires_approval)
                for a in result.assignments
            ],
            warnings=result.warnings,
            run=_run_dto(result.run),
            usage=_usage([result.run]),
        )

    @app.post(
        "/v1/meeting/transcribe",
        response_model=TranscriptResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    async def meeting_transcribe(request: Request) -> TranscriptResponse:
        """The body is the file itself (application/octet-stream). It is kept in a temporary file and removed."""
        if transcriber is None:
            raise HTTPException(503, "Ses kaydını metne çevirme bu ortamda açık değil.")

        handle, name = tempfile.mkstemp(prefix="isdlc-recording-")
        try:
            size = 0
            with os.fdopen(handle, "wb") as file:
                async for chunk in request.stream():
                    size += len(chunk)
                    if size > MAX_RECORDING_BYTES:
                        raise HTTPException(413, "Kayıt en fazla 500 MB olabilir.")
                    file.write(chunk)
            if size == 0:
                raise HTTPException(400, "Kayıt boş.")

            try:
                # Minutes of CPU work: run off the event loop so health checks still answer.
                result = await run_in_threadpool(transcriber.transcribe, Path(name))
            except TranscriptionError as error:
                logger.info("Recording could not be read: %s", error)
                raise HTTPException(400, "Kayıt okunamadı; ses ya da video dosyası seçin.") from error
        finally:
            os.remove(name)

        truncated = len(result.text) > MAX_MEETING_NOTES
        text = result.text[:MAX_MEETING_NOTES] if truncated else result.text
        return TranscriptResponse(
            text=text,
            duration_seconds=round(result.duration_seconds),
            language=result.language,
            truncated=truncated,
            model_name=result.model_name,
            usage=UsageDto(model=result.model_name, audio_seconds=round(result.duration_seconds)),
        )

    def knowledge_store() -> KnowledgeStore:
        if knowledge is None:
            raise HTTPException(503, "Bilgi bankası bu ortamda açık değil.")
        return knowledge

    @app.post(
        "/v1/knowledge/documents",
        response_model=KnowledgeDocumentResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def knowledge_index(request: KnowledgeDocumentRequest) -> KnowledgeDocumentResponse:
        """Indexing a document again replaces its passages. CPU work on a local model; FastAPI runs it off the loop."""
        store = knowledge_store()
        count = _index_call(lambda: store.index(request.tenant_id, request.document_id, request.title, request.text))
        return KnowledgeDocumentResponse(chunk_count=count, embedding_model=store.model_name)

    @app.delete(
        "/v1/knowledge/tenants/{tenant_id}/documents/{document_id}",
        status_code=204,
        dependencies=[Depends(check_key)],
    )
    def knowledge_remove(tenant_id: int, document_id: int) -> None:
        store = knowledge_store()
        _index_call(lambda: store.remove(tenant_id, document_id))

    @app.post(
        "/v1/knowledge/ask",
        response_model=KnowledgeAskResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def knowledge_ask(request: KnowledgeAskRequest) -> KnowledgeAskResponse:
        store = knowledge_store()
        passages = _index_call(
            lambda: store.search(request.tenant_id, request.question, KNOWLEDGE_PASSAGES, settings.knowledge_min_score))
        if not passages:
            # Nothing in the documents is close to the question: the model is not called, so no tokens are spent.
            return KnowledgeAskResponse(found=False, answer=None, sources=[], warnings=[], run=None)

        agent = KnowledgeAgent(make_llm(request.model))
        result = _run(lambda: agent.answer(request.question, passages))
        return KnowledgeAskResponse(
            found=result.found,
            answer=result.answer,
            sources=[
                KnowledgeSourceDto(
                    document_id=p.document_id, chunk_index=p.chunk_index, text=p.text, score=round(p.score, 3))
                for p in result.sources
            ],
            warnings=result.warnings,
            run=_run_dto(result.run),
            usage=_usage([result.run]),
        )

    @app.post(
        "/v1/chat/reply",
        response_model=ChatReplyResponse,
        response_model_by_alias=True,
        dependencies=[Depends(check_key)],
    )
    def chat_reply(request: ChatReplyRequest) -> ChatReplyResponse:
        warnings: list[str] = []
        passages = []
        question = next((m.text for m in reversed(request.messages) if not m.is_assistant), "")
        question = _MENTION.sub("", question).strip()
        if request.use_knowledge and knowledge is not None and question:
            try:
                passages = knowledge.search(request.tenant_id, question, CHAT_PASSAGES, settings.knowledge_min_score)
            except KnowledgeError as error:
                # The assistant still answers from the conversation and the project.
                logger.warning("Knowledge search failed for chat: %s", error)
                warnings.append("Bilgi bankasına şu an ulaşılamadı; cevap belgelere bakılmadan yazıldı.")

        agent = ChatAgent(make_llm(request.model))
        messages = [ChatMessage(m.author, m.is_assistant, m.text) for m in request.messages]
        result = _run(lambda: agent.reply(messages, request.project_context, passages))
        return ChatReplyResponse(
            answer=result.answer,
            sources=[
                KnowledgeSourceDto(
                    document_id=p.document_id, chunk_index=p.chunk_index, text=p.text, score=round(p.score, 3))
                for p in result.sources
            ],
            warnings=warnings + result.warnings,
            run=_run_dto(result.run),
            usage=_usage([result.run]),
        )

    return app


def _index_call(call: Callable[[], T]) -> T:
    """The vector database failing becomes a 503 the backend shows as is."""
    try:
        return call()
    except KnowledgeError as error:
        logger.warning("Knowledge index failed: %s", error)
        raise HTTPException(503, "Bilgi bankasının arama dizinine şu an ulaşılamıyor. Biraz sonra tekrar deneyin.") from error


def _run(call: Callable[[], T]) -> T:
    """Runs an agent; model failures become a 503 with a Turkish message the backend shows as is."""
    try:
        return call()
    except LlmError as error:
        logger.warning("Model call failed: %s (code %s)", error, error.code)
        raise HTTPException(503, _llm_error_message(error.code)) from error
    except AgentOutputError as error:
        logger.warning("Model output unusable: %s", error)
        raise HTTPException(503, "Model iki denemede de geçerli bir cevap vermedi. Tekrar deneyin.") from error


def _run_dto(run: RunInfo) -> RunDto:
    return RunDto(
        task=run.task,
        prompt_version=run.prompt_version,
        model_name=run.model_name,
        masked_count=run.masked_count,
        input_tokens=run.input_tokens,
        output_tokens=run.output_tokens,
    )


def _usage(runs: list[RunInfo]) -> UsageDto | None:
    """The model calls of one request added up; the model is the one that answered last."""
    if not runs:
        return None
    inputs = [run.input_tokens for run in runs if run.input_tokens is not None]
    outputs = [run.output_tokens for run in runs if run.output_tokens is not None]
    return UsageDto(
        model=runs[-1].model_name,
        input_tokens=sum(inputs) if inputs else None,
        output_tokens=sum(outputs) if outputs else None,
    )


def _llm_error_message(code: int | None) -> str:
    """Shown to the user by the backend, so it is Turkish and has no technical detail."""
    if code == 429:
        return "Yapay zekâ servisinin kotası doldu. Biraz bekleyip tekrar deneyin."
    if code in (401, 403, 404):
        return "Yapay zekâ modeli kullanılamıyor; servis ayarlarının kontrol edilmesi gerekiyor."
    return "Yapay zekâ servisi şu an yoğun ya da ulaşılamıyor. Birkaç dakika sonra tekrar deneyin."


# For `uvicorn isdlc_ai.server:app`. Only reads ai/.env; the model is called per request.
app = create_app()
