using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Registry;

/// <summary>
/// Propostas por funcionalidade (PB-6): quando a mesma regra do motor aponta o mesmo arquivo em várias revisões, vira um candidato
/// "problema conhecido" para a pessoa decidir. O texto sai só de dados do motor (id da regra, caminho e contagem), nunca do trecho do
/// achado nem de texto de modelo, então não há como um arquivo hostil escrever o candidato. Um candidato por arquivo, uma vez só:
/// o que a pessoa recusou não volta, e há um teto de pendentes para a fila não crescer sem ninguém olhar.
/// </summary>
public sealed partial class ReviewRepeatProposer(IReviewReader reviews, IKnowledgeStore store, KnowledgeRegistryService registry)
{
    public const string Source = "review-repeat";
    // O rótulo só marca que não foi uma pessoa quem escreveu: a classificação do candidato é "inferida", nunca "declarada".
    public const string Label = "motor-de-revisao";
    public const int MinReviews = 3;
    public const int WindowReviews = 20;
    public const int MaxPending = 20;
    public const int MaxRulesListed = 5;

    /// <summary>Devolve os candidatos criados nesta chamada. Nunca derruba a revisão: o que não puder ser proposto fica de fora.</summary>
    public IReadOnlyList<KnowledgeEntry> Propose(string projectId)
    {
        var existing = store.List(projectId);
        var pending = existing.Count(item => item.Origin.Source == Source && item.State == KnowledgeStates.Candidate);
        var known = existing.Where(item => item.Origin.Source == Source).Select(item => item.Origin.RunId).ToHashSet(StringComparer.Ordinal);

        var recent = reviews.List(projectId).Take(WindowReviews).ToList();
        var repeated = recent
            .SelectMany(review => review.Findings.Where(finding => ValidRule(finding.RuleId)).Select(finding => (review.Id, finding.Path, finding.RuleId)).Distinct())
            .GroupBy(item => item.Path, StringComparer.Ordinal)
            .Select(byPath => (Path: byPath.Key, Rules: byPath.GroupBy(item => item.RuleId, StringComparer.Ordinal)
                .Select(byRule => (Rule: byRule.Key, Reviews: byRule.Count())).Where(rule => rule.Reviews >= MinReviews)
                .OrderByDescending(rule => rule.Reviews).ThenBy(rule => rule.Rule, StringComparer.Ordinal).ToList()))
            .Where(item => item.Rules.Count > 0 && !known.Contains(item.Path))
            .OrderByDescending(item => item.Rules.Sum(rule => rule.Reviews)).ThenBy(item => item.Path, StringComparer.Ordinal);

        var created = new List<KnowledgeEntry>();
        foreach (var item in repeated)
        {
            if (pending + created.Count >= MaxPending) break;
            try
            {
                created.Add(registry.Propose(projectId, KnowledgeKinds.KnownProblem, Title(item.Path), Text(item.Path, item.Rules), [item.Path],
                    new KnowledgeOrigin(Source, item.Path, Label)));
            }
            catch (Exception ex) when (ex is EngineException or Protocol.ParamException)
            {
                // Arquivo que sumiu, caminho fora do projeto, limite do registro: sem candidato, sem erro para quem pediu a revisão.
            }
        }
        return created;
    }

    private static string Title(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var title = $"Achados repetidos em {name}";
        return title.Length <= KnowledgeRegistryService.MaxTitle ? title : title[..KnowledgeRegistryService.MaxTitle];
    }

    private static string Text(string path, IReadOnlyList<(string Rule, int Reviews)> rules)
    {
        var listed = string.Join(", ", rules.Take(MaxRulesListed).Select(rule => $"{rule.Rule} ({rule.Reviews} revisões)"));
        var more = rules.Count > MaxRulesListed ? $" e mais {rules.Count - MaxRulesListed}" : string.Empty;
        return $"A revisão automática apontou {path} de novo em revisões diferentes: {listed}{more}. " +
               "É um sinal de que o arquivo repete um problema; confira nos relatórios antes de tratar como regra do projeto.";
    }

    private static bool ValidRule(string? ruleId) => ruleId is { Length: > 0 and <= 32 } && RuleIdPattern().IsMatch(ruleId);

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex RuleIdPattern();
}
