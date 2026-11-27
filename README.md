# CommodityDocs

[![CI](https://github.com/ferfrey/CommodityDocs/actions/workflows/ci.yml/badge.svg)](https://github.com/ferfrey/CommodityDocs/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-pgvector-4169E1)

Ask questions about USDA commodity market reports and get answers **grounded in the source documents**, with numbered citations down to the page.
A retrieval-augmented generation (RAG) API built with ASP.NET Core, postgres + pgvector and Azure OpenAI.

```http
POST {{HostAddress}}/api/chat
Content-Type: application/json
Accept: application/json

{
  "question": "What is the wheat forecast in trade year 2026/27?"
}
```

```json
{
  "answer": "The global wheat trade in 2026/27 is forecast to be lower this month, with decreased imports for both Turkey and Iraq. Exports are expected to decline from Russia and Ukraine, more than offsetting increased exports from Argentina. Specifically, ...[2][3].\n\nAdditionally, the total world wheat exports for 2026/27...[1].",
  "sources": [
    {
      "number": 1,
      "documentTitle": "grain",
      "pageNumber": 6,
      "similarity": 0.689
    },
    {
      "number": 2,
      "documentTitle": "grain",
      "pageNumber": 4,
      "similarity": 0.663
    },
    {
      "number": 3,
      "documentTitle": "grain",
      "pageNumber": 7,
      "similarity": 0.638
    }
  ],
  "answered": true
}
```

## How it works

```mermaid
flowchart LR
    subgraph Ingestion
        A[PDF upload] --> B[Extract text per page<br/>PdfPig]
        B --> C[Chunk<br/>sliding window + overlap]
        C --> D[Embed<br/>Azure OpenAI]
        D --> E[(postgres + pgvector)]
    end
    subgraph Question
        Q[Question] --> F[Embed]
        F --> G[Cosine search top-K<br/>HNSW index]
        E --> G
        G --> H{Similarity ≥ threshold?}
        H -- no --> N[No information answer]
        H -- yes --> P[Prompt with numbered sources]
        P --> M[Chat model]
        M --> R[Answer + citations]
    end
```

### Ingestion

Each PDF is hashed so re-uploading the same file is a no-op `alreadyIndexed: true`. Text is extracted per page and split into overlapping chunks that never cross pages, which keeps citations tied to an exact page. Embeddings are generated in batches and the document and its chunks are stored in postgres + pgvector.

### Answering

The question is embedded and matched against chunks using cosine similarity. Chunks below `MinSimilarity` are discarded. If nothing relevant is left, the API answers without calling the model.

### Grounding

System prompt is carefully created and restricts the model to the sources, requires a citation after each claim, treats document text as data and has an exact fallback sentence (`answered: false`).

## Tech stack

- **API**: ASP.NET Core (.NET 10), FastEndpoints, ProblemDetails
- **AI**: Azure OpenAI (`text-embedding-3-small`, `gpt-4.1-mini`) via Microsoft.Extensions.AI
- **Storage**: PostgreSQL 17 + pgvector (HNSW, cosine), Dapper
- **PDF**: PdfPig
- **Infra**: Docker Compose
- **Tests**: xUnit v3 (Microsoft.Testing.Platform), FluentAssertions

## Getting started

**Prerequisites:** Docker, Azure OpenAI resource with embedding and chat deployment. .NET 10 SDK for running tests or running the APP outside Docker.

```bash
git clone https://github.com/ferfrey/CommodityDocs.git
cd CommodityDocs
cp .env.example .env        # then set AI_ENDPOINT and AI_API_KEY
docker compose up -d --build
```

The API is at `http://localhost:5230` (OpenAPI: `/openapi/v1.json`).

1. Download a report from the [data source](#data-source) into `docs/`.
2. Upload it:
   ```bash
   curl -F "file=@docs/grain.pdf;type=application/pdf" http://localhost:5230/api/documents
   ```
3. Ask a question, using [`CommodityDocs.Api.http`](CommodityDocs.Api/CommodityDocs.Api.http) or curl:
   ```bash
   curl -H "Content-Type: application/json" \
        -d '{"question":"How many metric tons have US corn exports reached in 2025/26?"}' \
        http://localhost:5230/api/chat
   ```

## API

- `POST /api/documents`: upload a PDF (multipart, ≤ 20 MB). Returns `documentId`, `alreadyIndexed` and `chunkCount`.
- `GET /api/documents`: list indexed documents with their chunk counts.
- `POST /api/chat`: ask a question (1–1000 chars). Returns `answer`, `sources` and `answered`.

Errors are returned as [RFC 9457 ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457) with a `traceId`: 400 validation, 422 unreadable PDF, 500 unexpected.

## Configuration

All settings are read from `.env` by Docker Compose, see [`.env.example`](.env.example).

| Variable                                            | Default                                 | Description                                        |
| --------------------------------------------------- | --------------------------------------- | -------------------------------------------------- |
| `AI_ENDPOINT`                                       | **required**                            | Azure OpenAI endpoint                              |
| `AI_API_KEY`                                        | **required**                            | Azure OpenAI key                                   |
| `AI_CHAT_DEPLOYMENT`                                | `gpt-4.1-mini`                          | Chat model deployment                              |
| `AI_EMBEDDING_DEPLOYMENT`                           | `text-embedding-3-small`                | Embedding deployment (must output 1536 dimensions) |
| `CHUNKING_MAX_CHARS`                                | `1500`                                  | Max characters per chunk                           |
| `CHUNKING_OVERLAP_CHARS`                            | `200`                                   | Overlap between consecutive chunks                 |
| `RAG_TOPK`                                          | `5`                                     | Chunks retrieved per question                      |
| `RAG_MIN_SIMILARITY`                                | `0.3`                                   | Minimum cosine similarity for a chunk to be used   |
| `RAG_TEMPERATURE`                                   | `0.2`                                   | Model temperature                                  |
| `RAG_MAX_OUTPUT_TOKENS`                             | `800`                                   | Max answer length                                  |
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | `commoditydocs`, `postgres`, `postgres` | Database settings                                  |

## Running tests

```bash
dotnet test --project CommodityDocs.Tests/CommodityDocs.Tests.csproj
```

## Roadmap

- [x] **Stage 1 – Ingestion:** PDF -> chunks -> embeddings -> pgvector
- [x] **Stage 2 – Questions:** similarity search, threshold, answers with citations
- [ ] **Stage 3 – Streaming UI:** React frontend, streamed answers, cancellation
- [ ] **Stage 4 – Production concerns:** per-user document permissions, rate limiting, evals (including prompt-injection cases), Entra ID authentication to Azure OpenAI instead of API keys
- [ ] **Stage 5 – Tables:** extract report tables into SQL and let the model query them through tool calling

## Known limitations and next steps

### Numbers from report tables

**What happens:** PDF text extraction flattens tables into a sequence of numbers without columns or headers. When a retrieved chunk comes from a table, the model has to guess which number belongs to which row and column.

**What I observed:** I asked about the 2026/27 wheat trade outlook, the model reported a "total world wheat exports" of 49,000 thousand tons, far below what pdf says. The number came from a flattened table and was read out of context.

**Current mitigation:** the system prompt only allows numbers that appear explicitly in the context, and asks the model to say when a table's structure is unclear. After this change, the incorrect totals disappeared.

**Next step:** extract tables into postgres and expose them to the model as a tool. Narrative questions keep using RAG meanwhile numeric questions can query structured data. Embeddings are good at finding meaning but bad at exact values.

### Charts

Charts are ignored during ingestion. A possible improvement is extracting chart images and describing them with a vision-capable model at ingestion time, storing the descriptions as additional data.

## Data source

[Grain: World Markets and Trade](https://apps.fas.usda.gov/psdonline/circulars/grain.pdf), published monthly by the USDA Foreign Agricultural Service. U.S. government work, in the public domain. Reports are downloaded from the official source and are not stored in this repository.

## License

[MIT](LICENSE.md)
