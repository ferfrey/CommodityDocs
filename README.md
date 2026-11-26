# CommodityDocs

[![CI](https://github.com/ferfrey/CommodityDocs/actions/workflows/ci.yml/badge.svg)](https://github.com/ferfrey/CommodityDocs/actions/workflows/ci.yml)
Ask questions about USDA commodity market reports and get answers grounded in the source documents, with page-level citations.

## Work in progress:

- answer step: decide whether stream or simple answer, always with cancellation

## Done:

- implement Upload endpoint
- connect to azure openai to generate embeddings
- ingestion step: pdf -> chunks -> embeddings -> postgres
- implement chat endpoint
- questions step: similarity search, threshold, answers with citations

## Production concerns/future work:

- per-user document permissions: store who owns each file and filter access by user
- per-user rate limits
- evals
- log token usage
- authenticate to Azure OpenAI using Entra Id instead of Api Key

## Future work:

- documents may contain tables with data, evaluate how to ingest them into the model: tool calling?
  - embeddings are bad to query exact numbers.

## Built with:

- ASP.NET Core
- FastEndpoints
- Postgresql
- pgvector
- Azure OpenAI
- Docker Compose
- xUnit
- FluentAssertions

## Running locally:

**Prerequisites:** .NET 10 SDK, Docker

1. Download a report (see Data source)
2. Configure your `.env` file, use `.env.example` as a template
3. Run the application `docker compose up -d`
4. Use the `CommodityDocs.Api\CommodityDocs.Api.http` file to consume the APIs

## Data source:

[Grain: World Markets and Trade](https://www.fas.usda.gov/data/grain-world-markets-and-trade), published monthly by the USDA Foreign Agricultural Service. U.S. government work, in the public domain. Reports are downloaded from the official source and are not stored in this repository.
