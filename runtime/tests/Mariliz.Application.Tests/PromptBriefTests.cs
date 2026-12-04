using Mariliz.Application.Context;

namespace Mariliz.Application.Tests;

public sealed class PromptBriefTests
{
    private static PromptBrief BaseBrief() =>
        PromptBriefComposer.Compose("p-1", "loja", "melhorar o frete", new IndexSearchResult(true, 1,
        [
            new IndexedHit(IndexedHitKind.File, "src/Frete.cs", 3, "Frete", false, "public class Frete { }", null)
        ], 0));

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
        Assert.Equal(PromptBriefModelResult.Skipped, brief.ModelState);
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

    [Fact]
    public void ApplyModel_used_preserva_original_e_anexa_leitura()
    {
        var original = BaseBrief();
        var model = new PromptBriefModelResult(
            PromptBriefModelResult.Used, "Leitura do frete",
            [new PromptBriefClaim("Há Frete no código", [0])],
            ["Falta regra de prazo?"], null, 1, 10, 5);

        var brief = PromptBriefComposer.ApplyModel(original, model);

        Assert.Equal(original.OriginalText, brief.OriginalText);
        Assert.Equal(PromptBriefModelResult.Used, brief.ModelState);
        Assert.Equal("Leitura do frete", brief.ModelReading);
        Assert.Equal(model.Claims, brief.Claims);
        Assert.Equal(model.OpenQuestions, brief.OpenQuestions);
        Assert.Null(brief.ModelFailureCode);
        Assert.Contains("## Leitura conferida", brief.ClarifiedBrief, StringComparison.Ordinal);
        Assert.Contains(brief.Limitations, line => line.Contains("pedido original permanece inalterado", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplyModel_failed_preserva_original_e_nao_usa_leitura()
    {
        var original = BaseBrief();
        var model = PromptBriefModelResult.Fail("MODEL_INVALID_RESPONSE", 1);

        var brief = PromptBriefComposer.ApplyModel(original, model);

        Assert.Equal(original.OriginalText, brief.OriginalText);
        Assert.Equal(PromptBriefModelResult.Failed, brief.ModelState);
        Assert.Equal("MODEL_INVALID_RESPONSE", brief.ModelFailureCode);
        Assert.Null(brief.ModelReading);
        Assert.DoesNotContain("Leitura conferida", brief.ClarifiedBrief, StringComparison.Ordinal);
        Assert.Contains(brief.Limitations, line => line.Contains("MODEL_INVALID_RESPONSE", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplyModel_unavailable_preserva_original()
    {
        var original = BaseBrief();
        var model = PromptBriefModelResult.Skip(PromptBriefModelResult.Unavailable);

        var brief = PromptBriefComposer.ApplyModel(original, model);

        Assert.Equal(original.OriginalText, brief.OriginalText);
        Assert.Equal(PromptBriefModelResult.Unavailable, brief.ModelState);
        Assert.Null(brief.ModelReading);
        Assert.Contains(brief.Limitations, line => line.Contains("PROMPT_BRIEF_MODEL_UNAVAILABLE", StringComparison.Ordinal));
        Assert.DoesNotContain("Leitura conferida", brief.ClarifiedBrief, StringComparison.Ordinal);
    }
}

