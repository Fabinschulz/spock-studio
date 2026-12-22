using Mariliz.Core.Text;
using L = Mariliz.Application.Analysis.ArchitectureLayers;

namespace Mariliz.Application.Analysis;

// A camada sai do nome do projeto (Catalog.Application, Mariliz.Infrastructure.Cloud) ou, sem nome conhecido, da pasta (src/BuildingBlocks/Mediator).
// Um projeto sem camada reconhecida não gera achado de direção. Só nomes e direção: não lê arquivo nenhum.
internal static class DotnetLayers
{
    private static readonly Dictionary<string, string> LayerBySegment = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Domain"] = L.Domain, ["Core"] = L.Domain, ["Entities"] = L.Domain, ["Model"] = L.Domain, ["Models"] = L.Domain,
        ["Application"] = L.Application, ["UseCases"] = L.Application,
        ["Infrastructure"] = L.Infrastructure, ["Infra"] = L.Infrastructure, ["Persistence"] = L.Infrastructure, ["Data"] = L.Infrastructure,
        ["DataAccess"] = L.Infrastructure, ["Integrations"] = L.Infrastructure, ["Integration"] = L.Infrastructure, ["Adapters"] = L.Infrastructure,
        ["Api"] = L.Host, ["WebApi"] = L.Host, ["Web"] = L.Host, ["Host"] = L.Host, ["Hosts"] = L.Host, ["Worker"] = L.Host, ["Cli"] = L.Host,
        ["Runtime"] = L.Host, ["Server"] = L.Host, ["Functions"] = L.Host, ["Gateway"] = L.Host,
        ["SharedKernel"] = L.Shared, ["Shared"] = L.Shared, ["Common"] = L.Shared, ["BuildingBlocks"] = L.Shared, ["Kernel"] = L.Shared,
        ["Contracts"] = L.Shared, ["Abstractions"] = L.Shared
    };

    internal static string LayerOf(string path, bool isTest)
    {
        var segments = NameOf(path).Split('.');
        if (isTest || segments.Any(segment => segment.EndsWith("Test", StringComparison.OrdinalIgnoreCase)
                || segment.EndsWith("Tests", StringComparison.OrdinalIgnoreCase)))
            return L.Tests;
        foreach (var segment in segments.Reverse())
            if (LayerBySegment.TryGetValue(segment, out var layer)) return layer;
        foreach (var folder in ProjectPath.Parent(path).Split('/').Reverse())
        {
            if (folder.Equals("tests", StringComparison.OrdinalIgnoreCase) || folder.Equals("test", StringComparison.OrdinalIgnoreCase)) return L.Tests;
            if (LayerBySegment.TryGetValue(folder, out var layer)) return layer;
        }
        return L.Unknown;
    }

    internal static string Label(string layer) => layer switch
    {
        L.Domain => "domínio",
        L.Application => "aplicação",
        L.Infrastructure => "infraestrutura",
        L.Host => "host",
        L.Shared => "compartilhado",
        L.Tests => "testes",
        _ => "camada não reconhecida"
    };

    // Só a direção conhecida conta: domínio e compartilhado no centro, depois aplicação, infraestrutura e o host por fora.
    internal static bool Violates(string from, string to)
    {
        if (from is L.Tests or L.Host or L.Unknown) return false;
        if (to == L.Tests) return true;
        return to != L.Unknown && Rank(to) > Rank(from);
    }

    internal static string NameOf(string csproj) => Path.GetFileNameWithoutExtension(csproj);

    private static int Rank(string layer) => layer switch
    {
        L.Domain or L.Shared => 0,
        L.Application => 1,
        L.Infrastructure => 2,
        _ => 3
    };
}
