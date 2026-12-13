using Mariliz.Application.Ide;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Tests;

public sealed class IdeAdapterMatrixTests
{
    [Fact]
    public void Catalogo_tem_os_tres_adaptadores_tipados()
    {
        Assert.Equal([IdeIds.ClaudeCode, IdeIds.Codex, IdeIds.Cursor], IdeAdapterCatalog.All.Select(adapter => adapter.Id).ToArray());
    }

    [Theory]
    [InlineData(IdeIds.Cursor)]
    [InlineData(IdeIds.ClaudeCode)]
    [InlineData(IdeIds.Codex)]
    public void Cada_adaptador_declara_as_capacidades_do_gateway(string ideId)
    {
        var declared = IdeAdapterCatalog.CapabilitiesOf(ideId).Select(row => row.Capability).ToHashSet(StringComparer.Ordinal);
        foreach (var capability in IdeCapabilities.All)
            Assert.Contains(capability, declared);
    }

    [Fact]
    public void Supported_exige_prova_e_nunca_so_arquivo_gerado()
    {
        foreach (var row in IdeAdapterCatalog.All.SelectMany(adapter => adapter.Capabilities))
        {
            if (row.Support != IdeCapabilitySupport.Supported) continue;
            Assert.Contains(row.Evidence, new[] { IdeCapabilityEvidence.Docs, IdeCapabilityEvidence.SpockProjection, IdeCapabilityEvidence.RealSession });
        }
    }

    [Fact]
    public void Cursor_e_honesto_nos_limites_da_janela_e_do_terminal()
    {
        var cursor = IdeAdapterCatalog.Find(IdeIds.Cursor)!;
        Assert.Contains(cursor.Capabilities, row => row.Capability == IdeCapabilities.PromptInjection && row.Support == IdeCapabilitySupport.Unsupported);
        Assert.Contains(cursor.Capabilities, row => row.Capability == IdeCapabilities.HookSessionStart && row.Support == IdeCapabilitySupport.PartiallySupported);
        Assert.Contains(cursor.Capabilities, row => row.Capability == IdeCapabilities.HookStop && row.Support == IdeCapabilitySupport.PartiallySupported);
        Assert.Contains(cursor.Capabilities, row => row.Capability == IdeCapabilities.AgentExecution && row.Support == IdeCapabilitySupport.Unsupported);

        var codex = IdeAdapterCatalog.Find(IdeIds.Codex)!;
        Assert.Contains(codex.Capabilities, row => row.Capability == IdeCapabilities.HookStop
            && row.Support == IdeCapabilitySupport.PartiallySupported
            && row.Evidence == IdeCapabilityEvidence.SpockProjection
            && row.Note!.Contains("decision/reason", StringComparison.Ordinal));

        var honesty = IdeAdapterCatalog.HonestyLimits(IdeIds.Cursor);
        Assert.Equal(4, honesty.Count);
        Assert.Contains(honesty, row => row.Surface == IdeHonestySurfaces.Window && row.Title == "Janela de agentes");
        Assert.Contains(honesty, row => row.Surface == IdeHonestySurfaces.Terminal && row.Note!.Contains("AGENTS.md", StringComparison.Ordinal));
        Assert.Contains(honesty, row => row.Surface == IdeHonestySurfaces.MidSession);
        Assert.Contains(honesty, row => row.Surface == IdeHonestySurfaces.EndOfTurn && row.Note!.Contains("followup_message", StringComparison.Ordinal));

        var codexHonesty = IdeAdapterCatalog.HonestyLimits(IdeIds.Codex);
        Assert.Contains(codexHonesty, row => row.Surface == IdeHonestySurfaces.EndOfTurn
            && row.Title == "Fim do turno"
            && row.Note!.Contains("decision/reason", StringComparison.Ordinal));

        var claude = IdeAdapterCatalog.Find(IdeIds.ClaudeCode)!;
        Assert.Contains(claude.Capabilities, row => row.Capability == IdeCapabilities.HookStop
            && row.Support == IdeCapabilitySupport.PartiallySupported
            && row.Evidence == IdeCapabilityEvidence.SpockProjection
            && row.Note!.Contains("decision/reason", StringComparison.Ordinal));

        var claudeHonesty = IdeAdapterCatalog.HonestyLimits(IdeIds.ClaudeCode);
        Assert.Contains(claudeHonesty, row => row.Surface == IdeHonestySurfaces.EndOfTurn
            && row.Title == "Fim do turno"
            && row.Note!.Contains("decision/reason", StringComparison.Ordinal));
    }

    [Fact]
    public void Arquivos_do_Harness_nao_promovem_Supported()
    {
        // Regra de honestidade: a matriz é estática no adaptador; gerar arquivos não altera o Support.
        var before = IdeAdapterCatalog.CapabilitiesOf(IdeIds.Cursor).Select(row => (row.Capability, row.Support, row.Surface)).ToList();
        var after = new CursorIdeAdapter().Capabilities.Select(row => (row.Capability, row.Support, row.Surface)).ToList();
        Assert.Equal(before, after);
    }
}
