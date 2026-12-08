"""Knowledge agent: answers a question from the passages the company's documents gave (isdlc_ai/knowledge.py).

Task:
    answer   an answer written only from the numbered passages, and the numbers of the passages it used

The passages are found by the search index before this runs; the model sees only them, never a whole document.
When they do not answer the question the model says so: it must not answer from its own knowledge.
"""

from dataclasses import dataclass, field

from pydantic import BaseModel, Field

from isdlc_ai.agents.base import RunInfo, Task, run_task
from isdlc_ai.knowledge import Passage
from isdlc_ai.llm import LlmClient

MAX_ANSWER = 4000


class KnowledgeLlmOutput(BaseModel):
    found: bool = Field(description="True only when the passages answer the question")
    answer: str | None = None
    sources: list[int] = Field(default_factory=list, description="1-based numbers of the passages the answer uses")


ANSWER = Task("knowledge.answer", "knowledge/answer.v1", KnowledgeLlmOutput)


@dataclass
class KnowledgeAnswer:
    found: bool
    answer: str | None
    sources: list[Passage]  # in the order the model cited them
    run: RunInfo
    warnings: list[str] = field(default_factory=list)


class KnowledgeAgent:
    def __init__(self, llm: LlmClient):
        self.llm = llm

    def answer(self, question: str, passages: list[Passage]) -> KnowledgeAnswer:
        result = run_task(self.llm, ANSWER, _message(question, passages))
        output = result.output

        warnings: list[str] = []
        cited: list[Passage] = []
        for number in dict.fromkeys(output.sources):  # keeps the first of a repeated number
            if 1 <= number <= len(passages):
                cited.append(passages[number - 1])
            else:
                warnings.append(f"Cevap olmayan bir kaynağa ({number}) dayandı; o kaynak gösterilmedi.")

        answer = (output.answer or "").strip()[:MAX_ANSWER] or None
        found = output.found and answer is not None
        if not found:
            return KnowledgeAnswer(False, None, [], result.info, warnings)
        if not cited:
            warnings.append("Cevap hangi belgeye dayandığını söylemedi; dikkatli değerlendirin.")
        return KnowledgeAnswer(True, answer, cited, result.info, warnings)


def _message(question: str, passages: list[Passage]) -> str:
    parts = [f"Soru: {question.strip()}", "", "Kaynaklar:"]
    for number, passage in enumerate(passages, start=1):
        parts.append(f"[{number}] Belge: {passage.title}\n{passage.text}")
    return "\n\n".join(parts)
