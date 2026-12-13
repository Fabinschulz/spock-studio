using System.Collections.Concurrent;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// Acrescenta ao histórico do projeto a cobertura do mapa e os três sinais de risco (QD-13). A conta usa a avaliação mais recente que
/// tem o mapa de rotas lido, o plano e a última execução dela, e o histórico do git a partir do commit em que a avaliação nasceu. Só
/// leitura: não roda nada, não chama modelo e não grava. Se o git não responde, o histórico continua inteiro e o sinal de mudanças
/// aparece como "não lido".
/// </summary>
public sealed class AssessmentPanelService(QualityAssessmentService assessments, IAssessmentArtifacts artifacts, WorkspaceAuthorizer workspace, GitHistoryReader git)
{
    private const int CacheLimit = 4;

    // Um commit não muda: a contagem de um commit vale para sempre e o painel não lê o git de novo a cada abertura.
    private readonly ConcurrentDictionary<string, (IReadOnlyDictionary<string, int> Counts, int Commits, bool Complete)> _cache = new(StringComparer.Ordinal);

    public async Task<AssessmentHistory> WithCoverageAsync(string projectId, AssessmentHistory history, CancellationToken ct)
    {
        foreach (var record in assessments.List(projectId, QualityAssessmentService.MaxStored))
        {
            if (artifacts.FindSurface(projectId, record.Id) is not { } map) continue;
            var plan = artifacts.FindPlan(projectId, record.Id);
            var execution = artifacts.FindExecution(projectId, record.Id);
            var results = CoverageCalculator.ResultsOf(execution, plan);
            var (changes, source) = await ChangesAsync(projectId, record, ct);
            var (summary, items) = CoverageCalculator.Calculate(map.Items, plan?.Plan, results, changes);
            return history with
            {
                Coverage = new HistoryCoverage(record.Id, map.ScannedAt, CoverageCalculator.ResultsMatch(execution, plan), CoverageCalculator.Formula, summary, items, items.Count,
                    source, Limitations(map, plan, execution, source, summary))
            };
        }
        return history;
    }

    private async Task<(IReadOnlyDictionary<string, int>? Counts, ChangeSource Source)> ChangesAsync(string projectId, AssessmentRecord record, CancellationToken ct)
    {
        if (record.Source is not { State: GitStates.Repository, Commit: { } commit }) return (null, new ChangeSource(false, 0, false));
        if (_cache.TryGetValue(commit, out var cached)) return (cached.Counts, new ChangeSource(true, cached.Commits, cached.Complete));
        try
        {
            var history = await git.ReadAsync(workspace.RequireRoot(projectId), commit, null, ct);
            if (history is null) return (null, new ChangeSource(false, 0, false));
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var file in history.Commits.SelectMany(item => item.Files.Select(CoverageCalculator.Key).Distinct(StringComparer.Ordinal)))
                counts[file] = counts.GetValueOrDefault(file) + 1;
            if (_cache.Count >= CacheLimit) _cache.Clear();
            _cache[commit] = (counts, history.Commits.Count, history.Complete);
            return (counts, new ChangeSource(true, history.Commits.Count, history.Complete));
        }
        catch (EngineException)
        {
            // O projeto deixou de estar autorizado ou a pasta sumiu: o sinal de mudanças fica "não lido", e o resto do painel segue.
            return (null, new ChangeSource(false, 0, false));
        }
    }

    private static List<string> Limitations(StoredSurface map, StoredPlan? plan, ExecutionRecord? execution, ChangeSource source, CoverageSummary summary)
    {
        var limits = new List<string>
        {
            $"A conta é sobre o mapa de rotas lido do código em {map.ScannedAt:yyyy-MM-dd HH:mm} UTC (React Router e ASP.NET). Rota montada em execução, curinga e rota que o mapa não leu não entram: não são nem cobertas nem descobertas.",
            "Percorrer não é testar bem: um cenário fraco, que só abre a tela, conta como cobertura da tela. Cobertura de linhas de teste unitário é outra coisa e não está aqui."
        };
        if (summary.OutOfCalculation > 0)
            limits.Add($"{summary.OutOfCalculation} item(ns) do código ficaram fora da conta por terem caminho montado em execução ou curinga.");
        if (plan is null) limits.Add("A avaliação não tem plano de testes: nenhum item tem cenário.");
        else if (execution is null) limits.Add("O plano ainda não foi executado: há cenário, mas nenhum resultado, então a cobertura é zero.");
        else if (execution.State == ExecutionStates.Running) limits.Add("A execução ainda não terminou: o resultado entra quando ela acabar.");
        else if (!CoverageCalculator.ResultsMatch(execution, plan)) limits.Add("O plano mudou depois da última execução: o resultado de antes não é ligado aos itens, e a cobertura é zero até rodar de novo.");
        if (!source.Read) limits.Add("O histórico do git não foi lido (sem repositório, sem commit na avaliação ou git indisponível): o sinal de mudanças fica sem valor.");
        else
        {
            limits.Add($"Mudanças: quantos dos {source.Commits} commits mais recentes até o da avaliação tocaram o arquivo que declara o item. Merges ficam de fora, e renomear conta como apagar e criar.");
            if (!source.Complete) limits.Add("O git devolveu mais commits do que o motor lê: a contagem é a dos mais recentes.");
        }
        return limits;
    }
}
