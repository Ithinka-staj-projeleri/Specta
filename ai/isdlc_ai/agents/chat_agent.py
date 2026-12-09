"""Chat agent: the assistant of Mesajlar (docs/chat.md), in a person's own conversation or a project team's group.

Task:
    reply   an answer to the latest message, from the conversation, the project (as text from the backend) and the
            Bilgi Bankası passages closest to the latest message (found before this runs)

The backend saves the answer as a message; the assistant creates no record.
"""

from dataclasses import dataclass, field

from pydantic import BaseModel, Field

from isdlc_ai.agents.base import RunInfo, Task, run_task
from isdlc_ai.knowledge import Passage
from isdlc_ai.llm import LlmClient

MAX_ANSWER = 6000


class ChatLlmOutput(BaseModel):
    answer: str
    sources: list[int] = Field(default_factory=list, description="1-based numbers of the passages the answer uses")


REPLY = Task("chat.reply", "chat/reply.v1", ChatLlmOutput)


@dataclass
class ChatMessage:
    author: str  # the person's name, or "Asistan"
    is_assistant: bool
    text: str


@dataclass
class ChatReply:
    answer: str
    sources: list[Passage]  # in the order the model cited them
    run: RunInfo
    warnings: list[str] = field(default_factory=list)


class ChatAgent:
    def __init__(self, llm: LlmClient):
        self.llm = llm

    def reply(self, messages: list[ChatMessage], project_context: str | None, passages: list[Passage]) -> ChatReply:
        result = run_task(self.llm, REPLY, _message(messages, project_context, passages))
        output = result.output

        warnings: list[str] = []
        cited: list[Passage] = []
        for number in dict.fromkeys(output.sources):  # keeps the first of a repeated number
            if 1 <= number <= len(passages):
                cited.append(passages[number - 1])
            else:
                warnings.append(f"Cevap olmayan bir kaynağa ({number}) dayandı; o kaynak gösterilmedi.")

        answer = output.answer.strip()[:MAX_ANSWER]
        return ChatReply(answer, cited, result.info, warnings)


def _message(messages: list[ChatMessage], project_context: str | None, passages: list[Passage]) -> str:
    parts = ["Konuşma:"]
    parts.extend(f"{'Asistan' if m.is_assistant else m.author}: {m.text.strip()}" for m in messages)
    if project_context:
        parts += ["", "Proje:", project_context.strip()]
    if passages:
        parts += ["", "Kaynaklar:"]
        parts.extend(f"[{number}] Belge: {p.title}\n{p.text}" for number, p in enumerate(passages, start=1))
    return "\n".join(parts)
