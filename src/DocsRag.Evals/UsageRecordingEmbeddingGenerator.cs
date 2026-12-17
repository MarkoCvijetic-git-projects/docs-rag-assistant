using Microsoft.Extensions.AI;

namespace DocsRag.Evals;

/// <summary>Records the model ID and input tokens of every embedding call, for the run's configuration and cost.</summary>
public sealed class UsageRecordingEmbeddingGenerator(IEmbeddingGenerator<string, Embedding<float>> inner)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    public long InputTokens { get; private set; }

    public string? ModelId { get; private set; }

    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var result = await base.GenerateAsync(values, options, cancellationToken);
        InputTokens += result.Usage?.InputTokenCount ?? 0;
        ModelId ??= result.FirstOrDefault()?.ModelId;
        return result;
    }
}
