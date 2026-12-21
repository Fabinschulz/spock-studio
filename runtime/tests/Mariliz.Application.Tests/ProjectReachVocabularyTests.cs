using System.Reflection;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;

namespace Mariliz.Application.Tests;

// Os vocabulários do cliente são escritos à mão e ficam presos ao motor por estes testes: um nome que o motor mudou ou tirou quebra aqui, não em produção.
public partial class ProjectReachVocabularyTests
{
    private static string Python(string module) => File.ReadAllText(Path.Combine(ContractFiles.Root, "intelligence", "knowledge", "analysis", module));

    private static Dictionary<string, string> Constants(string source) =>
        PythonConstant().Matches(source).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value, StringComparer.Ordinal);

    private static List<string> Values(Type type) =>
        [.. type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!)];

    [Fact]
    public void As_faixas_de_forca_sao_as_do_motor_e_so_elas()
    {
        var strength = Constants(Python("strength.py"));

        Assert.Equal([strength["STRONG"], strength["PROBABLE"], strength["POSSIBLE"]], ImpactStrength.All);
        Assert.Equal(ImpactStrength.All.Order(StringComparer.Ordinal), Values(typeof(ImpactStrength)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Todo_tipo_de_ponto_cego_do_cliente_existe_no_motor_com_o_mesmo_texto()
    {
        var engine = Constants(Python("blind_spots.py")).Values.ToHashSet(StringComparer.Ordinal);

        Assert.All(Values(typeof(BlindSpotKinds)), kind => Assert.Contains(kind, engine));
        Assert.Equal(Values(typeof(BlindSpotKinds)).Count, Values(typeof(BlindSpotKinds)).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Os_estados_da_semente_sao_os_do_grafo()
    {
        var graph = File.ReadAllText(Path.Combine(ContractFiles.Root, "intelligence", "knowledge", "graph.py"));
        var line = Regex.Match(graph, "^READ, UNMAPPED, NO_EXTRACTOR, NOT_INDEXED, NOT_READ = (.+)$", RegexOptions.Multiline).Groups[1].Value;
        var engine = Regex.Matches(line, "\"([A-Za-z]+)\"").Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(engine, Values(typeof(ReachSeedStates)));
    }

    [Fact]
    public void Os_limites_do_pedido_sao_os_do_contrato_do_motor()
    {
        var contract = File.ReadAllText(Path.Combine(ContractFiles.Root, "intelligence", "contracts", "messages.py"));
        var limits = Regex.Matches(contract, @"^(REACH_[A-Z_]+) = (\d+)$", RegexOptions.Multiline).ToDictionary(match => match.Groups[1].Value, match => int.Parse(match.Groups[2].Value));

        Assert.Equal(
            (ReachQuery.DefaultDepth, ReachQuery.MaxDepth, ReachQuery.DefaultPerDepth, ReachQuery.DefaultTotal, ReachQuery.PerDepthCeiling, ReachQuery.TotalCeiling),
            (limits["REACH_DEFAULT_DEPTH"], limits["REACH_MAX_DEPTH"], limits["REACH_DEFAULT_PER_DEPTH"], limits["REACH_DEFAULT_TOTAL"], limits["REACH_MAX_PER_DEPTH"], limits["REACH_MAX_TOTAL"]));
        Assert.Equal(MapKinds.All, Regex.Match(contract, @"^REACH_KINDS = \((.+)\)$", RegexOptions.Multiline).Groups[1].Value.Split(',').Select(item => item.Trim().Trim('"')).Where(item => item.Length > 0));
    }

    [GeneratedRegex("^([A-Z][A-Z_]*) = \"([a-z_]+)\"$", RegexOptions.Multiline)]
    private static partial Regex PythonConstant();
}
