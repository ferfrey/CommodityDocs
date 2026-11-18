# CommodityDocs
Ask questions about USDA commodity market reports and get answers grounded in the source documents, with page-level citations.

## Work in progress:
- implement apis
- connect to openai (options, register)
- ingestion step: pdf -> chunks -> embeddings -> postgres
- questions step: similarity search, threshold, answeres with citations
- answer step: decide whether stream or simple answer, always with cancellation

## Future work:
- per-user document permissions, rate limits, evals, Azure OpenAI auth (Entra ID vs Api key)
- documents may contain tables with data, evaluate how to ingest them into the model: tool calling?

## Data source:
[Grain: World Markets and Trade](https://www.fas.usda.gov/data/grain-world-markets-and-trade), published monthly by the USDA Foreign Agricultural Service. U.S. government work, in the public domain. Reports are downloaded from the official source and are not stored in this repository.

## Built with:
- ASP.NET Core
- FastEndpoints
- Postgresql
- pgvector
- Azure OpenAPI
- Docker Compose

## Running locally:
**Prerequisites:** .NET 10 SDK, Docker

1. Download a report (see Data source)
2. Run the application `docker compose u -d`
3. Use the `CommodityDocs.Api\CommodityDocs.Api.http` file to consume the APIs
