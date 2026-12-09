"""Bilgi bankası (knowledge base): a company's documents split into passages, turned into vectors and searched.

The backend keeps the documents and their files; this service keeps only the search index in Qdrant (a separate
vector database, QDRANT_URL). The index can be built again from the backend's documents at any time.

Vectors are made on this machine with a local open model (KNOWLEDGE_EMBEDDING_MODEL; BGE-M3 through FlagEmbedding by
default, the others through fastembed): a document's text never leaves it while it is indexed. Only when a question is answered are the few passages found sent to the text
model (agents/knowledge_agent.py), masked like every other assistant's input.

The model's library is optional (requirements-knowledge.txt; the Docker image installs it). Without it, or without
QDRANT_URL, the service still runs and says the knowledge base is off.

Every point carries its company (tenant_id); every search and removal filters on it. The backend sends the signed-in
user's company, never one from the request body.
"""

import importlib.util
import re
import threading
import uuid
from dataclasses import dataclass
from typing import Protocol

# About a paragraph; small enough that a found passage is about one thing (a passage mixing topics scores low for each).
CHUNK_SIZE = 600
CHUNK_OVERLAP = 100
# One document's text; about 150 pages. Longer text is refused by the server.
MAX_TEXT = 300_000
# Multilingual and trained for search (docs/knowledge-base.md → Embedding modeli). Runs through FlagEmbedding (torch);
# every other model name goes through fastembed.
DEFAULT_EMBEDDING_MODEL = "BAAI/bge-m3"
FLAG_MODELS = {"BAAI/bge-m3": 1024}
# BGE-M3 reads up to 8192 tokens; a passage is about 600 characters, so this is only a guard.
FLAG_MAX_TOKENS = 512
# Files of the model's repository the service never reads.
FLAG_SKIPPED_FILES = ["onnx/*", "imgs/*"]

# Fixed, so a passage's point id is the same every time it is indexed (indexing again replaces it).
_POINT_NAMESPACE = uuid.UUID("6f1f3b9a-6a0e-4c1e-9d7b-2f6f1c0b9e51")


class KnowledgeError(Exception):
    """The vector database could not be reached or refused the request."""


def available(model_name: str = DEFAULT_EMBEDDING_MODEL) -> bool:
    """Whether the library the model needs is installed."""
    library = "FlagEmbedding" if model_name in FLAG_MODELS else "fastembed"
    return importlib.util.find_spec(library) is not None


def make_embedder(model_name: str = DEFAULT_EMBEDDING_MODEL, cache_dir: str | None = None) -> "Embedder":
    """BGE-M3 through FlagEmbedding, every other model through fastembed."""
    if model_name in FLAG_MODELS:
        return FlagEmbedder(model_name, cache_dir)
    return FastEmbedder(model_name, cache_dir)


class Embedder(Protocol):
    model_name: str
    dimension: int

    def embed_passages(self, texts: list[str]) -> list[list[float]]: ...

    def embed_query(self, text: str) -> list[float]: ...


class FastEmbedder:
    """A local open model through fastembed (ONNX, no torch). Loaded on first use and kept, like Whisper."""

    def __init__(self, model_name: str = DEFAULT_EMBEDDING_MODEL, cache_dir: str | None = None):
        from fastembed import TextEmbedding

        known = {m["model"]: m["dim"] for m in TextEmbedding.list_supported_models()}
        if model_name not in known:
            raise ValueError(f"fastembed does not support the embedding model '{model_name}'.")
        self.model_name = model_name
        self.dimension = known[model_name]
        self._cache_dir = cache_dir
        self._model = None
        self._lock = threading.Lock()
        self._query_prefix, self._passage_prefix = _prefixes(model_name)

    def embed_passages(self, texts: list[str]) -> list[list[float]]:
        return [vector.tolist() for vector in self._load().embed([self._passage_prefix + t for t in texts])]

    def embed_query(self, text: str) -> list[float]:
        return next(iter(self._load().embed([self._query_prefix + text]))).tolist()

    def _load(self):
        # One model per process: loading takes seconds and some hundred MB, so requests share it.
        with self._lock:
            if self._model is None:
                from fastembed import TextEmbedding

                self._model = TextEmbedding(self.model_name, cache_dir=self._cache_dir)
            return self._model


class FlagEmbedder:
    """BGE-M3 through BAAI's FlagEmbedding (torch, CPU). Only its dense vectors are used; it needs no prefixes.

    The model can also make sparse (word weight) vectors for a hybrid search later; they are not stored yet.
    """

    def __init__(self, model_name: str = DEFAULT_EMBEDDING_MODEL, cache_dir: str | None = None):
        if model_name not in FLAG_MODELS:
            raise ValueError(f"FlagEmbedding is not set up for the embedding model '{model_name}'.")
        self.model_name = model_name
        self.dimension = FLAG_MODELS[model_name]
        self._cache_dir = cache_dir
        self._model = None
        self._lock = threading.Lock()

    def embed_passages(self, texts: list[str]) -> list[list[float]]:
        return self._encode(texts)

    def embed_query(self, text: str) -> list[float]:
        return self._encode([text])[0]

    def _encode(self, texts: list[str]) -> list[list[float]]:
        output = self._load().encode(
            texts, batch_size=16, max_length=FLAG_MAX_TOKENS, return_dense=True, return_sparse=False,
            return_colbert_vecs=False)
        return [vector.tolist() for vector in output["dense_vecs"]]

    def _load(self):
        # One model per process, like FastEmbedder: loading takes seconds and about 2 GB of memory.
        with self._lock:
            if self._model is None:
                from FlagEmbedding import BGEM3FlagModel
                from huggingface_hub import snapshot_download

                # Only the PyTorch weights: the repository also holds an ONNX copy (another 2.2 GB) and images.
                path = snapshot_download(self.model_name, cache_dir=self._cache_dir, ignore_patterns=FLAG_SKIPPED_FILES)
                # fp16 is for GPUs; on a CPU it is slower and less exact.
                self._model = BGEM3FlagModel(path, use_fp16=False, normalize_embeddings=True, devices="cpu")
            return self._model


def _prefixes(model_name: str) -> tuple[str, str]:
    """(query, passage) prefixes the model was trained with; fastembed does not add them. Others take text as it is."""
    name = model_name.lower()
    if "e5" in name:
        return "query: ", "passage: "
    if "embeddinggemma" in name:
        return "task: search result | query: ", "title: none | text: "
    if "qwen3-embedding" in name:
        return "Instruct: Given a question, retrieve passages that answer it\nQuery:", ""
    return "", ""


@dataclass
class Passage:
    document_id: int
    chunk_index: int
    title: str
    text: str
    score: float


def split_text(text: str, size: int = CHUNK_SIZE, overlap: int = CHUNK_OVERLAP) -> list[str]:
    """Passages of about `size` characters, cut at a paragraph or sentence end where there is one.

    Consecutive passages share up to `overlap` characters, so a sentence on a boundary is found from either side.
    """
    text = re.sub(r"[ \t]+", " ", text)
    text = re.sub(r"\n{3,}", "\n\n", text).strip()
    if not text:
        return []

    chunks: list[str] = []
    start = 0
    while start < len(text):
        end = min(start + size, len(text))
        if end < len(text):
            end = _cut_point(text, start, end)
        chunk = text[start:end].strip()
        if chunk:
            chunks.append(chunk)
        if end >= len(text):
            break
        # Step back for the overlap, then forward to a word start so a passage never begins mid-word.
        next_start = max(end - overlap, start + 1)
        space = text.find(" ", next_start, end)
        start = space + 1 if space != -1 else next_start
    return chunks


def _cut_point(text: str, start: int, end: int) -> int:
    """The best place to end a passage in text[start:end]: a paragraph, then a sentence, then a word end."""
    floor = start + (end - start) // 2  # never cut a passage to less than half its size
    for separator in ("\n\n", "\n", ". ", "? ", "! ", "; ", ", ", " "):
        at = text.rfind(separator, floor, end)
        if at != -1:
            return at + len(separator)
    return end


class KnowledgeStore:
    """The search index in Qdrant: one collection per embedding model, every point tagged with its company."""

    def __init__(self, client, embedder: Embedder):
        """client is a qdrant_client.QdrantClient; QdrantClient(":memory:") in tests."""
        self._client = client
        self._embedder = embedder
        # A different model makes vectors of a different size and meaning, so it gets its own collection;
        # changing the model means indexing the documents again (the backend's "Yeniden işle").
        slug = re.sub(r"[^a-z0-9]+", "-", embedder.model_name.lower()).strip("-")
        self.collection = f"knowledge-{slug}"
        self._ready = False
        self._lock = threading.Lock()

    @property
    def model_name(self) -> str:
        return self._embedder.model_name

    def index(self, tenant_id: int, document_id: int, title: str, text: str) -> int:
        """Replaces the document's passages with new ones. Returns how many there are now."""
        from qdrant_client import models

        chunks = split_text(text)
        self._ensure_collection()
        try:
            # The model is loaded (downloaded the first time) here; a failure is reported like the database's.
            vectors = self._embedder.embed_passages(chunks) if chunks else []
            self.remove(tenant_id, document_id)
            if chunks:
                self._client.upsert(
                    collection_name=self.collection,
                    points=[
                        models.PointStruct(
                            id=str(uuid.uuid5(_POINT_NAMESPACE, f"{tenant_id}:{document_id}:{i}")),
                            vector=vector,
                            payload={
                                "tenant_id": tenant_id,
                                "document_id": document_id,
                                "chunk_index": i,
                                "title": title,
                                "text": chunk,
                            },
                        )
                        for i, (chunk, vector) in enumerate(zip(chunks, vectors))
                    ],
                    wait=True,
                )
        except KnowledgeError:
            raise
        except Exception as error:  # the client raises several types (HTTP, gRPC, its own)
            raise KnowledgeError(str(error)) from error
        return len(chunks)

    def remove(self, tenant_id: int, document_id: int) -> None:
        """Takes the document out of the search; nothing happens when it was never indexed."""
        from qdrant_client import models

        self._ensure_collection()
        try:
            self._client.delete(
                collection_name=self.collection,
                points_selector=models.FilterSelector(filter=_filter(tenant_id, document_id)),
                wait=True,
            )
        except Exception as error:
            raise KnowledgeError(str(error)) from error

    def search(self, tenant_id: int, question: str, limit: int, min_score: float) -> list[Passage]:
        """The company's passages closest to the question, best first; only those at least min_score close."""
        self._ensure_collection()
        try:
            vector = self._embedder.embed_query(question)
            found = self._client.query_points(
                collection_name=self.collection,
                query=vector,
                query_filter=_filter(tenant_id),
                limit=limit,
                score_threshold=min_score,
                with_payload=True,
            ).points
        except Exception as error:
            raise KnowledgeError(str(error)) from error
        return [
            Passage(
                document_id=int(point.payload["document_id"]),
                chunk_index=int(point.payload["chunk_index"]),
                title=str(point.payload.get("title") or ""),
                text=str(point.payload["text"]),
                score=float(point.score),
            )
            for point in found
        ]

    def _ensure_collection(self) -> None:
        if self._ready:
            return
        from qdrant_client import models

        with self._lock:
            if self._ready:
                return
            try:
                if not self._client.collection_exists(self.collection):
                    self._client.create_collection(
                        collection_name=self.collection,
                        vectors_config=models.VectorParams(size=self._embedder.dimension, distance=models.Distance.COSINE),
                    )
                    # Every query filters on the company; the index keeps that fast as companies are added.
                    for field in ("tenant_id", "document_id"):
                        self._client.create_payload_index(self.collection, field, models.PayloadSchemaType.INTEGER)
            except Exception as error:
                raise KnowledgeError(str(error)) from error
            self._ready = True


def _filter(tenant_id: int, document_id: int | None = None):
    from qdrant_client import models

    must = [models.FieldCondition(key="tenant_id", match=models.MatchValue(value=tenant_id))]
    if document_id is not None:
        must.append(models.FieldCondition(key="document_id", match=models.MatchValue(value=document_id)))
    return models.Filter(must=must)
