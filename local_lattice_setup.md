# Local Lattice Setup (Nexus + Insight + Ollama)

This guide walks through standing up Nexus, the Insight submodule, and local Ollama models on a Windows dev machine using Docker Desktop.

Steps are grouped as: **Prerequisites → Config files → Environment → Launch → Configure models in Nexus**.

---

## Part 1 — Prerequisites

### 1. Clone / have Nexus

Make sure you have the `nexus` repository on your machine.

### 2. Pull the Insight submodule

If your `deeplynx.insight` folder is empty, the submodule hasn't been initialized. From the root of the `nexus` repo run:

```bash
git submodule update --init --recursive
```

### 3. Install Ollama

Download and install Ollama from <https://ollama.com/>.

### 4. Pull the models

Open a terminal and run each of the following:

| Model | Purpose | Command |
|---|---|---|
| `llama3.2:latest` | LLM | `ollama run llama3.2` |
| `bge-m3:latest` | Embeddings | `ollama pull bge-m3` |
| `glm-ocr:latest` | OCR | `ollama run glm-ocr` |

> `ollama run` will pull the model and then drop you into an interactive prompt — type `/bye` to exit once the download finishes.

Verify everything is present:

```bash
ollama list
```

---

## Part 2 — Config files in `nexus/`

### 5. Create `nexus/Dockerfiles/ui/Dockerfile.dev`

```dockerfile
FROM node:22-alpine
WORKDIR /usr/src/app

RUN apk --no-check-certificate add wget ca-certificates
RUN wget -q -P /usr/local/share/ca-certificates/ http://certstore.inl.gov/pki/CAINLROOT_B64.crt
RUN /usr/sbin/update-ca-certificates
ENV NODE_EXTRA_CA_CERTS=/etc/ssl/certs/ca-certificates.crt
ENV SSL_CERT_FILE=/etc/ssl/certs/ca-certificates.crt

COPY deeplynx.UI/package.json deeplynx.UI/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci

EXPOSE 3000
CMD ["npx", "concurrently", "npm run dev:auth", "npm run dev:vite -- --host 0.0.0.0"]
```

### 6. Create `nexus/docker-compose.override.yaml`

Place this next to the existing `docker-compose.yaml` in the `nexus` folder. Docker Compose picks up `docker-compose.override.yaml` automatically — **the filename must be spelled exactly `override`** or it will be silently ignored.

```yaml
services:
  ui:
    build:
      context: ./
      dockerfile: Dockerfiles/ui/Dockerfile.dev
    environment:
      NODE_ENV: development
      CHOKIDAR_USEPOLLING: "true"   # Windows/Docker Desktop: host FS events often don't reach the container
    volumes:
      - ./deeplynx.UI:/usr/src/app
      - /usr/src/app/node_modules   # anonymous volume so the host's (Windows) node_modules doesn't shadow the container's
    healthcheck:
      disable: true
  server:
    environment:
      LATTICE_MODEL: ${LATTICE_MODEL:-llama3.2:latest}
```

This does two things: it swaps the UI to the dev Dockerfile with hot-reload, and it sets `LATTICE_MODEL` on the `server` service without touching the tracked `docker-compose.yaml`. The value of `LATTICE_MODEL` must match your local Ollama model name **exactly** (including the `:latest` tag) — see step 13.

---

## Part 3 — Config files in `nexus/deeplynx.insight/`

### 7. Create `docker-compose.override.yaml` alongside Insight's `docker-compose.dev.yaml`

```yaml
x-worker-storage-override: &worker-storage-override
  volumes:
    - ${NEXUS_STORAGE_PATH}:/data
    - insight_storage:/data/insight

services:
  fastapi:
    volumes:
      - ${NEXUS_STORAGE_PATH}:/data:ro
      - insight_storage:/data/insight

  worker-file-downloader:
    <<: *worker-storage-override
  worker-pdf-to-img:
    <<: *worker-storage-override
  worker-image-file-to-image:
    <<: *worker-storage-override
  worker-img-to-text:
    <<: *worker-storage-override
  worker-txt-to-text:
    <<: *worker-storage-override
  worker-text-to-chunks:
    <<: *worker-storage-override
  worker-html-to-chunks:
    <<: *worker-storage-override
  worker-docx-to-chunks:
    <<: *worker-storage-override
  worker-tracking-service:
    <<: *worker-storage-override
```

### 8. Keep the local-only files out of git

These files are specific to your machine and should not be committed. Add them to each repo's local `.git/info/exclude` (works like `.gitignore` but is never committed itself).

**Nexus** — `nexus/.git/info/exclude`:

```gitignore
docker-compose.override.yaml
Dockerfiles/ui/Dockerfile.dev
```

**Insight** — because Insight is a submodule, its git directory lives inside the parent repo. Edit `nexus/.git/modules/deeplynx.insight/info/exclude`:

```gitignore
docker-compose.override.yaml
```

> If you're unsure where the submodule's git dir is, run `git rev-parse --git-dir` from inside `deeplynx.insight` — it prints the path, and `info/exclude` lives under it.

Verify with `git status` in both repos — the new files should no longer show as untracked.

---

## Part 4 — Environment variables

Nexus and Insight must point at the **same** storage folder on your host. Pick a folder that is **not** inside OneDrive (OneDrive's sync hooks cause file-locking and path issues with Docker bind mounts).

### 9. Nexus `.env` — set `STORAGE_DIRECTORY` and `LATTICE_MODEL`

```dotenv
STORAGE_DIRECTORY="C:/Users/<you>/ApplicationDev/NxsFiles"
LATTICE_MODEL=llama3.2:latest
```

### 10. Insight `.env` — add `NEXUS_STORAGE_PATH` and point the LLM section at Ollama

```dotenv
NEXUS_STORAGE_PATH="C:/Users/<you>/ApplicationDev/NxsFiles"

LLM_SERVER_URL=http://host.docker.internal:11434/v1
LLM_MODEL_NAME=llama3.2:latest
LLM_AUTH_TOKEN=
```

> Use forward slashes, and make sure the two storage paths are byte-for-byte identical. Create the folder if it doesn't exist yet.
>
> `LATTICE_MODEL` and `LLM_MODEL_NAME` must both match your local Ollama model name exactly (see step 13). Leave `LLM_AUTH_TOKEN` empty — local Ollama doesn't need one.

---

## Part 5 — Launch

### 11. Make sure the shared network and volume exist

Run both of these. If they come back with "already exists", that's fine — the goal is just to confirm they're there.

```bash
docker network create nexus_nexus-network
docker volume create nexus_object_storage
```

### 12. Bring up Nexus + Insight

From the `nexus` folder:

```bash
docker compose --profile insight up --build
```

The first build will take a while (npm install, Python deps, cert download). Subsequent runs are much faster thanks to the npm cache mount.

---

## Part 6 — Configure models in Nexus

### 13. Register the Ollama models in the Nexus UI

Once Nexus is up, open the UI and go to the organization's model configurations (**Edit Configuration**). Create three configurations, one per model.

**Model Name must match your local Ollama model exactly** — same spelling, same tag — everywhere it's referenced: in `ollama list`, in the Nexus model configuration, in `LATTICE_MODEL` (Nexus `.env` and override file), and in `LLM_MODEL_NAME` (Insight `.env`). `llama3.2` and `llama3.2:latest` are not interchangeable here.

Settings common to all three:

| Field | Value |
|---|---|
| Model Provider | `Ollama` |
| Server URL | `http://host.docker.internal:11434/v1` |
| This model requires a user token | *unchecked* |

> **Server URL:** some model types want the `/v1` suffix (OpenAI-compatible endpoint), others want the bare `http://host.docker.internal:11434`. If a model fails to connect with one, try the other.
>
> `host.docker.internal` is how containers reach Ollama running on your Windows host. Don't use `localhost` — inside the container that points at the container itself.

Per-model settings:

| # | Model Name | Model Type |
|---|---|---|
| 1 | `llama3.2:latest` | LLM |
| 2 | `bge-m3:latest` | Embedding |
| 3 | `glm-ocr:latest` | VLM |

Click **Save Changes** after each one.

---

## Troubleshooting

> **A note on local models:** the Ollama models used here are small and run on your machine, so extraction is less reliable than with a hosted model. Small, simple files tend to work fine; large or complex documents (many pages, dense tables, heavy formatting, scanned images) have a noticeably lower chance of succeeding. If an extraction fails, try a smaller or simpler file first to confirm the pipeline itself is working before digging into config.

- **`deeplynx.insight` is empty** → re-run step 2 (`git submodule update --init --recursive`).
- **UI changes not hot-reloading** → confirm `CHOKIDAR_USEPOLLING: "true"` is set and the override file is named `docker-compose.override.yaml` (check with `docker compose config` to see the merged result).
- **Insight workers can't see uploaded files** → `STORAGE_DIRECTORY` and `NEXUS_STORAGE_PATH` don't match, or the folder lives in OneDrive.
- **Network / volume not found** → run the commands in step 11.
- **Insight LLM errors (can't reach the model server / auth or connection failures from Insight)** → Insight is still pointed at a remote LLM. Set the LLM section of the Insight `.env` to local Ollama as in step 10 and restart:

  ```dotenv
  LLM_SERVER_URL=http://host.docker.internal:11434/v1
  LLM_MODEL_NAME=llama3.2:latest
  LLM_AUTH_TOKEN=
  ```

- **Model not found errors** → run `ollama list` and confirm the exact name and tag match what is configured in Nexus, `LATTICE_MODEL` (Nexus `.env` / override), and `LLM_MODEL_NAME` (Insight `.env`). Also try toggling the `/v1` suffix on the Server URL.
- **`424 Failed Dependency` — `LLM model 'llama3.2' was not found on the endpoint`** → you have a model name mismatch somewhere. The error itself tells you what Nexus asked for (`llama3.2`) versus what Ollama actually has (`llama3.2:latest`). Start with `LATTICE_MODEL` in the Nexus `.env` — that's the usual culprit — and make sure it includes the `:latest` tag. Then check `LLM_MODEL_NAME` in the Insight `.env` and the Nexus UI model config. Full error for reference:

  ```json
  {
      "type": "https://tools.ietf.org/html/rfc7231#section-6.6.1",
      "title": "Insight Service Error",
      "status": 424,
      "detail": "Insight /lattice_query failed with 424 Failed Dependency. LLM model 'llama3.2' was not found on the endpoint at http://host.docker.internal:11434/v1. Available models: glm-ocr:latest, llama3.2:latest, bge-m3:latest.",
      "traceId": "00-..."
  }
  ```
