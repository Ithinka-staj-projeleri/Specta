import os
from dataclasses import dataclass
from pathlib import Path

from dotenv import load_dotenv

from isdlc_ai.knowledge import DEFAULT_EMBEDDING_MODEL

AI_ROOT = Path(__file__).resolve().parent.parent


@dataclass(frozen=True)
class Settings:
    isdlc_api_url: str
    gemini_api_key: str | None
    gemini_model: str | None
    # Tried in order when the requested model is overloaded or out of quota (GEMINI_FALLBACK_MODELS, comma separated).
    gemini_fallback_models: tuple[str, ...] = ()
    # Shared with the backend (Agents:ServiceKey); when set, the HTTP service requires it.
    agent_service_key: str | None = None
    # Speech to text (isdlc_ai/transcription.py); used only when faster-whisper is installed.
    whisper_model: str = "small"
    whisper_device: str = "cpu"
    whisper_compute_type: str = "int8"
    # Bilgi bankası (isdlc_ai/knowledge.py): on only when QDRANT_URL is set and the model's library is installed.
    qdrant_url: str | None = None
    qdrant_api_key: str | None = None
    knowledge_embedding_model: str = DEFAULT_EMBEDDING_MODEL
    # Where the embedding model is downloaded; empty: the library's own folder (Hugging Face cache, or fastembed's).
    knowledge_model_cache: str | None = None
    # Passages less similar to the question than this are not used (cosine, 0–1). Set for BGE-M3, whose scores sit
    # high: it only drops passages that have nothing to do with the question (0.32–0.42 on the samples); whether the rest
    # answer it is the model's call (knowledge/answer.v1). A different model needs its own value.
    knowledge_min_score: float = 0.45


def load_settings() -> Settings:
    load_dotenv(AI_ROOT / ".env")
    return Settings(
        isdlc_api_url=os.getenv("ISDLC_API_URL", "http://localhost:5091").rstrip("/"),
        gemini_api_key=os.getenv("GEMINI_API_KEY") or None,
        gemini_model=os.getenv("GEMINI_MODEL") or None,
        gemini_fallback_models=tuple(
            m.strip() for m in (os.getenv("GEMINI_FALLBACK_MODELS") or "").split(",") if m.strip()
        ),
        agent_service_key=os.getenv("AGENT_SERVICE_KEY") or None,
        whisper_model=os.getenv("WHISPER_MODEL") or "small",
        whisper_device=os.getenv("WHISPER_DEVICE") or "cpu",
        whisper_compute_type=os.getenv("WHISPER_COMPUTE_TYPE") or "int8",
        qdrant_url=os.getenv("QDRANT_URL") or None,
        qdrant_api_key=os.getenv("QDRANT_API_KEY") or None,
        knowledge_embedding_model=os.getenv("KNOWLEDGE_EMBEDDING_MODEL") or DEFAULT_EMBEDDING_MODEL,
        knowledge_model_cache=os.getenv("KNOWLEDGE_MODEL_CACHE") or None,
        knowledge_min_score=float(os.getenv("KNOWLEDGE_MIN_SCORE") or 0.45),
    )
