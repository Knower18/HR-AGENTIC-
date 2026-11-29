using HrAssistant.Application.Assistant;
using HrAssistant.Application.Documents.Ports;

namespace HrAssistant.Tests.Unit;

/// <summary>
/// The per-document cap keeps a second policy in the evidence set even when one long document dominates the
/// similarity ranking — otherwise conflicting policies would never both reach the model.
/// </summary>
public class RagDiversityTests
{
    private static VectorHit Hit(Guid doc, string name, float score) =>
        new(Guid.NewGuid(), doc, name, ChunkIndex: 0, PageNumber: 1, Text: $"{name} chunk", Score: score);

    [Fact]
    public void A_single_document_cannot_fill_the_whole_evidence_set()
    {
        var policy = Guid.NewGuid();
        var handbook = Guid.NewGuid();
        var hits = new List<VectorHit>();
        for (var i = 0; i < 8; i++) hits.Add(Hit(policy, "Annual Leave Policy", 0.70f - i * 0.01f));
        hits.Add(Hit(handbook, "Employee Handbook", 0.55f));          // would be rank 9 without the cap

        var selected = RagService.SelectDiverse(hits.OrderByDescending(h => h.Score), topK: 8, maxPerDocument: 3);

        selected.Should().HaveCount(4);
        selected.Count(h => h.DocumentId == policy).Should().Be(3);
        selected.Should().ContainSingle(h => h.DocumentId == handbook);
        selected.Should().BeInDescendingOrder(h => h.Score);
    }

    [Fact]
    public void Top_k_is_still_respected()
    {
        var hits = Enumerable.Range(0, 20)
            .Select(i => Hit(Guid.NewGuid(), $"Doc {i}", 0.9f - i * 0.01f))
            .ToList();

        var selected = RagService.SelectDiverse(hits, topK: 5, maxPerDocument: 3);

        selected.Should().HaveCount(5);
        selected[0].DocumentName.Should().Be("Doc 0");
    }
}
