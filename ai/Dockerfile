# AI agent service (isdlc_ai/server.py). Built by docker-compose.yml: docker compose --profile ai up -d
FROM python:3.12-slim

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1

WORKDIR /app

# On top of requirements.txt: requirements-audio.txt adds speech to text for meeting recordings (faster-whisper),
# requirements-knowledge.txt the local embedding model for the knowledge base (BGE-M3 through FlagEmbedding).
COPY requirements.txt requirements-audio.txt requirements-knowledge.txt ./
# torch's CPU build first: FlagEmbedding would otherwise bring the CUDA build, several GB the service never uses.
RUN pip install --no-cache-dir torch --index-url https://download.pytorch.org/whl/cpu
RUN pip install --no-cache-dir -r requirements-audio.txt -r requirements-knowledge.txt

COPY isdlc_ai ./isdlc_ai

# Run as a normal user, not root.
# The Whisper and embedding models are downloaded on first use into this folder (a volume in docker-compose.yml,
# so they are kept).
RUN useradd --create-home agent && mkdir -p /home/agent/.cache/huggingface && chown -R agent /home/agent/.cache
USER agent

EXPOSE 8000
CMD ["uvicorn", "isdlc_ai.server:app", "--host", "0.0.0.0", "--port", "8000"]
