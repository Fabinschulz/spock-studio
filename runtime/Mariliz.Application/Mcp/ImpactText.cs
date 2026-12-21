using System.Text;
using Mariliz.Application.Context;

namespace Mariliz.Application.Mcp;

/// <summary>
/// O que só <c>spock_impact</c> escreve: o cabeçalho e os limites. O bloco por arquivo, o corte da travessia e os pontos cegos são de
/// <see cref="ImpactRendering"/>, comum aos consumidores do impacto; o orçamento de caracteres e a ordem do corte são de <see cref="ImpactTool"/>.
/// </summary>
internal static class ImpactText
{
    public const string TestsHeading = "## Testes a rodar";

    public static string Header(string target, string projectName, ImpactReport report)
    {
        var header = new StringBuilder($"# Impacto de {Quoted(target)} · {projectName}\n");
        if (report.Mode == ImpactModes.None)
            return header.Append(report.Indexed ? "Nada no índice responde a esse alvo." : "O projeto ainda não tem índice.").ToString();
        header.Append("Declarado em: ")
            .Append(string.Join("; ", report.Definitions.Take(5).Select(item => item.Line > 1 || report.Mode == ImpactModes.Symbol ? $"{item.Path}:{item.Line}" : item.Path)))
            .Append('\n');
        var depth = report.Reach.Depth > 1 ? $" em até {report.Reach.Depth} saltos (a força do caminho vai entre parênteses)" : "";
        return header.Append(report.Dependents.Count == 0 && report.Reach.Tests.Count == 0
            ? "Nenhum arquivo dependente achado."
            : $"{report.Total} arquivo(s) dependente(s) achado(s){depth}; linhas lidas do arquivo no disco.").ToString();
    }

    public static string Limits(IReadOnlyList<string> limitations) => $"## Limites\n{string.Join("\n", limitations.Select(item => $"- {item}"))}";

    private static string Quoted(string target) => target.Length <= 80 ? $"`{target}`" : $"`{target[..80]}...`";
}
