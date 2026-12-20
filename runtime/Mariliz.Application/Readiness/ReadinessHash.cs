using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Core.Text;

namespace Mariliz.Application.Readiness;

public static class ReadinessHash
{
    /// <summary>O hash da rodada inteira, calculado com o campo do hash vazio: a leitura confere que ninguém mexeu no arquivo.</summary>
    public static string Of(ReadinessRound round) => Hashing.Sha256(JsonSerializer.Serialize(round with { Hash = "" }, IntegrationJson.Options));

    /// <summary>
    /// A impressão do que importa na rodada (estado, impacto e perguntas com respostas), sem número, hora nem autor. Duas avaliações com a mesma
    /// impressão não geram rodada nova: reavaliar sem mudança não enche o histórico.
    /// </summary>
    public static string Fingerprint(string inputHash, string state, ReadinessImpact impact, IReadOnlyList<ReadinessQuestion> questions) =>
        Hashing.Sha256(JsonSerializer.Serialize(new { inputHash, state, impact, questions }, IntegrationJson.Options));
}
