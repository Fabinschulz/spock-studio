using Mariliz.Application.Context;

namespace Mariliz.Application.Tests;

public sealed class PromptBriefTests
{
    [Fact]
    public void Preserva_o_pedido_e_anexa_evidencias_sem_inventar_escopo()
    {
        var search = new IndexSearchResult(true, 2,
        [
            new IndexedHit(IndexedHitKind.File, "src/Frete.cs", 3, "Frete", false, "public class Frete { }", null),
            new IndexedHit(IndexedHitKind.File, "docs/frete.md", 1, "", true, "regras de frete", null)
        ], 0);

        var brief = PromptBriefComposer.Compose("p-1", "loja", "melhorar o frete", search);

        Assert.Equal("melhorar o frete", brief.OriginalText);
        Assert.Contains("## Pedido original (inalterado)", brief.ClarifiedBrief);
        Assert.Contains("melhorar o frete", brief.ClarifiedBrief);
        Assert.Equal(2, brief.Evidence.Count);
        Assert.Equal("src/Frete.cs", brief.Evidence[0].Path);
        Assert.True(brief.Evidence[1].Stale);
        Assert.Contains(brief.Limitations, line => line.Contains("não foi alterado", StringComparison.Ordinal));
        Assert.DoesNotContain("deve implementar", brief.ClarifiedBrief, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Sem_indice_ou_sem_match_deixa_limitacao_explicita()
    {
        var empty = PromptBriefComposer.Compose("p-1", "loja", "fazer algo", new IndexSearchResult(true, 0, [], 0));
        Assert.Empty(empty.Evidence);
        Assert.Contains(empty.Limitations, line => line.Contains("Nada no índice", StringComparison.Ordinal));

        var missing = PromptBriefComposer.Compose("p-1", "loja", "fazer algo", new IndexSearchResult(false, 0, [], 0));
        Assert.Contains(missing.Limitations, line => line.Contains("ainda não foi montado", StringComparison.Ordinal));
    }

    [Fact]
    public void Pedido_vazio_e_recusado()
    {
        var ex = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => PromptBriefComposer.NormalizeRequest("   "));
        Assert.Equal("PROMPT_BRIEF_EMPTY", ex.Code);
    }
}
