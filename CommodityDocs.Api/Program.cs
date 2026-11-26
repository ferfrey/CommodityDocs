using Azure.AI.OpenAI;
using CommodityDocs.Api.Errors;
using CommodityDocs.Api.Options;
using CommodityDocs.Api.Repositories;
using CommodityDocs.Api.Services;
using Dapper;
using FastEndpoints;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Npgsql;
using Pgvector.Dapper;
using System.ClientModel;

var builder = WebApplication.CreateBuilder(args);

// Add database connection
SqlMapper.AddTypeHandler(new VectorTypeHandler());
builder.Services.AddSingleton(_ =>
{
    var connString = builder.Configuration.GetConnectionString("Postgres");
    var dataSourceBuilder = new NpgsqlDataSourceBuilder(connString);
    dataSourceBuilder.UseVector();

    return dataSourceBuilder.Build();
});

// Add services to the container.
builder.Services.AddOpenApi();
builder.Services.AddFastEndpoints();
// - app registrations
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<IIngestionService, IngestionService>();
builder.Services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();
builder.Services.AddSingleton<ITextChunker, TextChunker>();
builder.Services.AddSingleton<IPromptBuilder, PromptBuilder>();
builder.Services.AddSingleton<IDocumentsRepository, DocumentsRepository>();
builder.Services.AddSingleton<IChunkRepository, ChunkRepository>();

// - app options
builder.Services.Configure<ChunkingOptions>(builder.Configuration.GetSection(ChunkingOptions.Key));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.Key));
builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.Key));

// - ai services
builder.Services.AddSingleton(sp =>
{
    var opt = sp.GetRequiredService<IOptions<AiOptions>>().Value;
    ArgumentNullException.ThrowIfNullOrEmpty(opt.Endpoint);
    ArgumentNullException.ThrowIfNullOrEmpty(opt.ApiKey);

    return new AzureOpenAIClient(new Uri(opt.Endpoint), new ApiKeyCredential(opt.ApiKey));
});
builder.Services.AddSingleton(sp =>
{
    var opt = sp.GetRequiredService<IOptions<AiOptions>>().Value;

    var client = sp.GetRequiredService<AzureOpenAIClient>();
    return client.GetEmbeddingClient(opt.EmbeddingDeployment)
        .AsIEmbeddingGenerator();
});
builder.Services.AddSingleton(sp =>
{
    var opt = sp.GetRequiredService<IOptions<AiOptions>>().Value;

    var client = sp.GetRequiredService<AzureOpenAIClient>();
    return client.GetChatClient(opt.ChatDeployment)
        .AsIChatClient();
});

// Add problem details
builder.Services.AddProblemDetails(opt =>
{
    opt.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Instance = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    };
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseFastEndpoints(c => c.Errors.UseProblemDetails());

app.Run();