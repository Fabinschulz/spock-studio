using System.Text.Json.Serialization;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Planning;

/// <param name="Cited">Caminhos citados no texto que existem no projeto e que as regras de conhecimento deixam ler.</param>
/// <param name="CitedMissing">Caminhos citados que não existem.</param>
/// <param name="Probable">Arquivos que a busca no índice devolveu para o texto do item.</param>
/// <param name="Impacted">Quem depende dos arquivos citados, segundo o mapa do índice, sem os testes.</param>
/// <param name="Impact">O que a leitura do mapa trouxe além dos nomes: testes, distância, corte, pontos cegos. Nulo quando o mapa não foi lido para o item.</param>
public sealed record ItemCodeSignals(
    IReadOnlyList<string> Cited, IReadOnlyList<string> CitedMissing, IReadOnlyList<string> Probable, IReadOnlyList<string> Impacted,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ItemImpact? Impact = null)
{
    public static readonly ItemCodeSignals Empty = new([], [], [], []);
}

/// <summary>A leitura do mapa para os arquivos citados de um item, já juntada: a mesma que o plano e o passo de impacto do ciclo carregam.</summary>
/// <param name="Reach">Os dependentes com distância e força, a profundidade, o corte e os arquivos velhos.</param>
/// <param name="Tests">Os testes a rodar, do mais perto e firme ao mais longe.</param>
/// <param name="BlindSpots">O que o mapa não vê; nunca vazio.</param>
public sealed record ItemImpact(PlanReach Reach, IReadOnlyList<PlanImpactFile> Tests, IReadOnlyList<PlanBlindSpot> BlindSpots);

/// <param name="IndexAvailable">O índice do projeto respondeu. Sem ele não há arquivos prováveis nem impactados.</param>
/// <param name="Isolation">O projeto aceita uma worktree por tarefa (é um repositório git); só com isso o plano põe tarefas em paralelo.</param>
public sealed record PlanCodeSignals(
    bool IndexAvailable, PlanIsolation Isolation, IReadOnlyDictionary<string, ItemCodeSignals> ByItem, IReadOnlyList<string> Limitations);

/// <summary>
/// Lê o projeto e o índice que o aplicativo já mantém (a mesma busca da IDE e o mesmo mapa do <c>spock_impact</c>); não cria índice nem
/// grava nada. Um caminho citado só vale se existe e se as regras de conhecimento do projeto deixam o Spock ler (nada de segredo).
/// O que vem da busca e do mapa é palpite e o plano o marca assim.
/// </summary>
public sealed class ProjectPlanningSignals(
    WorkspaceAuthorizer workspace, IProjectFilesFactory files, IProcessRunner runner, ProjectIndexSearch? search = null, ProjectImpact? impact = null) : IPlanningCodeSignals
{
    private const int ProbableWanted = 5;
    private const int SearchLimit = 8;
    private const int QueryTextChars = 300;
    private const int ImpactFiles = 3;
    private const int ImpactLimit = 8;
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(10);

    public async Task<PlanCodeSignals> ReadAsync(string projectId, IReadOnlyList<PlanItemInput> items, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var disk = files.Open(root);
        var limitations = new List<string>();
        var isolation = await IsolationAsync(root, disk, ct);

        var byItem = new Dictionary<string, ItemCodeSignals>(StringComparer.Ordinal);
        var indexed = search is not null;
        if (search is null)
            limitations.Add("O índice do projeto não está disponível neste motor: só valem os caminhos que os textos citam e que existem no projeto.");

        foreach (var item in items)
        {
            var (cited, missing) = Cited(disk, item);
            var probable = new List<string>();

            if (indexed && search is not null)
            {
                try
                {
                    var query = (item.Title + " " + Clipping.Cut(item.Text, QueryTextChars)).Trim();
                    var result = await search.ProbeAsync(workspace, projectId, query, SearchLimit, [], ct);
                    if (!result.Indexed)
                    {
                        indexed = false;
                        limitations.Add("O índice do projeto ainda não foi montado: sem ele não há arquivos prováveis nem mapa. No aplicativo, em Conhecimento, \"Atualizar agora\" monta o índice.");
                    }
                    else
                        probable.AddRange(result.Delivered.Where(hit => hit.Kind == IndexedHitKind.File && !hit.Stale && !cited.Contains(hit.Path, StringComparer.Ordinal))
                            .Select(hit => hit.Path).Distinct(StringComparer.Ordinal).Take(ProbableWanted));
                }
                catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException)
                {
                    indexed = false;
                    limitations.Add("O índice do projeto não respondeu; o plano seguiu sem arquivos prováveis nem mapa.");
                }
            }

            ItemImpact? reading = null;
            if (indexed && impact is not null && cited.Count > 0)
            {
                var query = ImpactReading.QueryFor(ImpactLimit);
                var reader = new ImpactReading();
                foreach (var path in cited.Where(path => !path.EndsWith('/')).Take(ImpactFiles))
                {
                    try
                    {
                        reader.Add(await impact.AnalyzeAsync(workspace, projectId, path, query, ct));
                    }
                    catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException)
                    {
                        reader.Silent(path);
                        limitations.Add("O mapa do índice não respondeu para um dos arquivos citados.");
                    }
                }
                reading = reader.Build(cited);
            }

            byItem[item.Key] = new ItemCodeSignals(cited, missing, probable, [.. reading?.Reach.Dependents.Select(file => file.Path) ?? []], reading);
        }
        return new PlanCodeSignals(indexed, isolation, byItem, [.. limitations.Distinct(StringComparer.Ordinal)]);
    }

    private static (IReadOnlyList<string> Cited, IReadOnlyList<string> Missing) Cited(IProjectFiles disk, PlanItemInput item)
    {
        var candidates = PlanningText.CitedPaths(PlanningText.Combined(item));
        var cited = new List<string>();
        var missing = new List<string>();
        var fileCandidates = new List<string>();
        foreach (var path in candidates)
        {
            if (path.EndsWith('/'))
            {
                if (disk.DirectoryExists(path.TrimEnd('/'))) cited.Add(path);
                else missing.Add(path);
            }
            else if (disk.FileExists(path)) fileCandidates.Add(path);
            else missing.Add(path);
        }
        // Arquivo existente que as regras de conhecimento não deixam ler (segredo, ignorado) sai sem aparecer: o plano não revela o que o Spock não lê.
        var readable = KnowledgeSources.EvaluatePaths(disk, fileCandidates).Where(entry => entry.Reason == KnowledgeSources.Exclusion.None).Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);
        cited.AddRange(fileCandidates.Where(readable.Contains));
        return ([.. cited.Order(StringComparer.Ordinal)], [.. missing.Order(StringComparer.Ordinal)]);
    }

    private async Task<PlanIsolation> IsolationAsync(string root, IProjectFiles disk, CancellationToken ct)
    {
        var inside = await GitExecutor.ForReading(runner).RunAsync(["rev-parse", "--is-inside-work-tree"], root, ct, GitTimeout);
        if (inside.NotFound)
            return disk.DirectoryExists(".git")
                ? new PlanIsolation(true, "O projeto tem repositório git (o git não respondeu aqui, mas a pasta .git existe): cada tarefa pode ter a própria worktree.")
                : new PlanIsolation(false, "O git não está instalado e o projeto não tem repositório: sem worktree por tarefa não há isolamento.");
        return inside.ExitCode == 0 && inside.StandardOutput.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)
            ? new PlanIsolation(true, "O projeto é um repositório git: cada tarefa pode ter a própria worktree.")
            : new PlanIsolation(false, "O projeto não é um repositório git: sem worktree por tarefa não há isolamento.");
    }
}
