using System.Text.RegularExpressions;
using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Tests.Fakes;

/// <summary>
/// Deterministic bag-of-words "embedding": every word (minus a few stop words that appear in every HR
/// document) is hashed into one of 512 buckets; the vector is L2-normalised so cosine similarity equals
/// word overlap. Good enough to make retrieval tests meaningful without OpenAI.
/// </summary>
public class FakeEmbeddingService : IEmbeddingService
{
    public const int Dimensions = 512;

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "of", "to", "in", "on", "for", "with", "by", "is", "are", "be", "can", "do", "does",
        "what", "how", "many", "which", "who", "when", "where", "why", "i", "my", "me", "we", "our", "you", "your",
        "it", "its", "this", "that", "these", "those", "as", "at", "from", "not", "no", "if", "any", "all", "per",
        "policy", "policies", "company", "employee", "employees", "hr", "department", "must", "may", "will", "should"
    };

    private static readonly Regex Word = new(@"[a-z0-9]+", RegexOptions.Compiled);

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Embed).ToList());

    public static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        foreach (Match match in Word.Matches(text.ToLowerInvariant()))
        {
            var word = match.Value;
            if (word.Length < 3 || StopWords.Contains(word)) continue;
            vector[StableHash(word) % Dimensions] += 1f;
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm > 0)
            for (var i = 0; i < vector.Length; i++) vector[i] /= norm;

        return vector;
    }

    private static int StableHash(string word)
    {
        unchecked
        {
            var hash = 23;
            foreach (var c in word) hash = hash * 31 + c;
            return hash & 0x7fffffff;
        }
    }
}
