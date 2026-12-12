using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Planning;

public static partial class PlanIds
{
    public const string Prefix = "pln-";

    [GeneratedRegex(@"\Apln-[0-9a-f]{12}\z")]
    private static partial Regex Pattern();

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    public static string New() => Prefix + Guid.NewGuid().ToString("N")[..12];
}

/// <summary>Onde as versões do plano ficam. Uma versão gravada nunca é reescrita além do estado e dos eventos dela.</summary>
public interface IPlanStore
{
    /// <summary>Os planos do projeto (um por seleção que foi sendo ajustada).</summary>
    IReadOnlyList<string> ListPlanIds(string projectId);

    /// <summary>Todas as versões do plano, da primeira à última. Uma versão ilegível ou com hash que não confere sai da lista e vai para quarentena.</summary>
    IReadOnlyList<PlanVersionRecord> Versions(string projectId, string planId);

    /// <summary>Grava a versão (por arquivo temporário e troca), no lugar da que tem o mesmo número.</summary>
    void Save(PlanVersionRecord record);
}

/// <summary>O hash do que a pessoa vê e aprova, e o da entrada que o gerou.</summary>
public static class PlanHash
{
    /// <summary>Do conteúdo calculado: é o que a aprovação liga. Não inclui versão, estado nem hora, que mudam sem o conteúdo mudar.</summary>
    public static string Of(PlanContent content) => Sha(JsonSerializer.Serialize(content, IntegrationJson.Options));

    /// <summary>Da entrada normalizada e dos sinais de código lidos: a mesma entrada com o mesmo código dá o mesmo hash, e é por ele que repetir não duplica.</summary>
    public static string OfBasis(PlanInput input, PlanCodeSignals signals)
    {
        var code = input.Items.OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new { item.Key, Signals = signals.ByItem.GetValueOrDefault(item.Key) ?? ItemCodeSignals.Empty }).ToList();
        return Sha(JsonSerializer.Serialize(new { input, code, signals.IndexAvailable, signals.Isolation, signals.Limitations }, IntegrationJson.Options));
    }

    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

public static class PlanErrors
{
    public const string NotFound = "PLAN_NOT_FOUND";
    public const string VersionConflict = "PLAN_VERSION_CONFLICT";
    public const string HashMismatch = "PLAN_HASH_MISMATCH";
    public const string Superseded = "PLAN_SUPERSEDED";
    public const string HasCycle = "PLAN_HAS_CYCLE";
}
