using Dapper;
using Npgsql;
using Pgvector;

namespace CommodityDocs.Api.Repositories;

public interface IChunkRepository
{
    Task<IReadOnlyList<Chunk>> SearchSimilarAsync(Vector embedding, int topK, CancellationToken ct);
}

public sealed record Chunk(
    Guid Id,
    Guid DocumentId,
    string DocumentTitle,
    int PageNumber,
    string Text,
    double Similarity);

public sealed class ChunkRepository(NpgsqlDataSource dataSource) : IChunkRepository
{
    public async Task<IReadOnlyList<Chunk>> SearchSimilarAsync(Vector embedding, int topK, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var result = await conn.QueryAsync<Chunk>(new CommandDefinition(
            @"
                SELECT  c.id,
                        c.document_id AS DocumentId,
                        d.title AS DocumentTitle,
                        c.page_number AS PageNumber,
                        c.content AS Text,
                        1 - (c.embedding <=> @embedding) AS Similarity
                FROM    chunks c
                   JOIN documents d ON d.id = c.document_id
                ORDER BY c.embedding <=> @embedding
                LIMIT @topK
            ",
            new
            {
                embedding,
                topK
            },
            cancellationToken: ct));

        return result.ToList();
    }
}