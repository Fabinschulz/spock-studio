using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// O par de modernização (projeto legado e projeto moderno) e o estado do espaço de comparação dele. Só a pessoa cria e remove um par. Nada do
/// par é lido se um dos dois projetos não estiver autorizado, e uma conexão com escopo (o vínculo de uma IDE) só enxerga o par quando os dois
/// projetos estão no escopo dela: fora dele o par responde como inexistente.
/// </summary>
public sealed class ModernizationPairService(
    WorkspaceAuthorizer workspace, IModernizationPairStore store, IClock clock, ParitySpaceClient spaces, ParityMatchClient matches, IParityDeclarationStore declarations,
    IParityObservationStore observations)
{
    public const string Invalid = "MODERNIZATION_PAIR_INVALID";
    public const string ProjectNotAuthorized = "MODERNIZATION_PAIR_PROJECT_NOT_AUTHORIZED";
    public const string Exists = "MODERNIZATION_PAIR_EXISTS";
    public const string NotFound = "MODERNIZATION_PAIR_NOT_FOUND";

    private readonly object _gate = new();

    public IReadOnlyList<ModernizationPairView> List() => [.. store.List().OrderBy(pair => pair.CreatedAt).ThenBy(pair => pair.Id, StringComparer.Ordinal).Select(View)];

    /// <summary>Os projetos autorizados, na ordem em que o Spock os lista: é de onde a pessoa escolhe os dois lados de um par novo.</summary>
    public IReadOnlyList<PairCandidate> Candidates() => [.. workspace.Projects().Select(project => new PairCandidate(project.ProjectId, project.DisplayName))];

    public ModernizationPairView Create(string legacyProjectId, string modernProjectId)
    {
        if (legacyProjectId == modernProjectId)
            throw new EngineException(Invalid, "O projeto legado e o projeto moderno precisam ser projetos diferentes.");
        RequireAuthorized(legacyProjectId, "legado");
        RequireAuthorized(modernProjectId, "moderno");
        lock (_gate)
        {
            // Os mesmos dois projetos em qualquer ordem: um par invertido compararia a mesma coisa com os papéis trocados.
            if (store.List().Any(pair => pair.Has(legacyProjectId) && pair.Has(modernProjectId)))
                throw new EngineException(Exists, "Estes dois projetos já formam um par de modernização. Remova o par existente antes de criar outro.");
            var created = new ModernizationPair(Ids.New(ModernizationPair.IdPrefix), legacyProjectId, modernProjectId, clock.UtcNow);
            store.Save(created);
            return View(created);
        }
    }

    /// <summary>
    /// Remove o par e apaga o espaço de comparação, as declarações e os vínculos de observação dele: sem o par eles não têm mais assunto. As
    /// avaliações do sistema de cada projeto ficam como estão. Vale mesmo com um projeto que deixou de estar autorizado: apagar o espaço não abre
    /// índice nenhum.
    /// </summary>
    public async Task<PairRemoval> RemoveAsync(string pairId, CancellationToken ct)
    {
        var pair = Find(pairId) ?? throw Missing();
        var dropped = await spaces.DropAsync(pair, ct);
        lock (_gate) store.Remove(pair.Id);
        declarations.RemoveAll(pair.Id);
        observations.RemoveAll(pair.Id);
        var gone = dropped.Answered && dropped.Space.State == ParitySpaceStates.Absent;
        return new PairRemoval(pair.Id, gone, gone ? [] : dropped.Limitations);
    }

    /// <summary>
    /// O par, só quando os dois projetos estão autorizados. <paramref name="inBinding"/> é o escopo de quem pede (o vínculo de uma IDE): um par com
    /// projeto fora dele responde como inexistente, para a conexão não ficar sabendo de projeto que não pode ler.
    /// </summary>
    public ModernizationPair Require(string pairId, Func<string, bool>? inBinding = null)
    {
        var pair = Find(pairId);
        if (pair is null || (inBinding is not null && !(inBinding(pair.LegacyProjectId) && inBinding(pair.ModernProjectId)))) throw Missing();
        RequireAuthorized(pair.LegacyProjectId, "legado");
        RequireAuthorized(pair.ModernProjectId, "moderno");
        return pair;
    }

    /// <summary>
    /// Os pares de que o projeto participa e que <see cref="Require"/> entregaria a quem pede: os dois projetos autorizados e dentro do escopo. Um par
    /// com o outro projeto fora dele não aparece, pelo mesmo motivo.
    /// </summary>
    public IReadOnlyList<ModernizationPair> ReadableWith(string projectId, Func<string, bool> inBinding) =>
    [
        .. store.List()
            .Where(pair => pair.Has(projectId) && new[] { pair.LegacyProjectId, pair.ModernProjectId }.All(id => inBinding(id) && workspace.IsAuthorized(id)))
            .OrderBy(pair => pair.CreatedAt).ThenBy(pair => pair.Id, StringComparer.Ordinal)
    ];

    /// <summary>O estado do espaço de comparação: só lê, dos dois índices e do arquivo do par.</summary>
    public Task<ParitySpaceReport> SpaceAsync(string pairId, CancellationToken ct, Func<string, bool>? inBinding = null) =>
        spaces.StatusAsync(Require(pairId, inBinding), ct);

    /// <summary>Abre o espaço de comparação do par, ou o refaz se a revisão de um dos lados mudou. Grava só no arquivo do par.</summary>
    public Task<ParitySpaceReport> OpenSpaceAsync(string pairId, CancellationToken ct) => spaces.OpenAsync(Require(pairId), ct);

    /// <summary>O casamento guardado do par: só lê, dos dois índices e do arquivo do par. Vale o mesmo escopo do estado do espaço.</summary>
    public Task<ParityMatchReport> MatchAsync(string pairId, CancellationToken ct, Func<string, bool>? inBinding = null, int limit = ParityMatchWire.DefaultLimit) =>
        matches.ReadAsync(Require(pairId, inBinding), ct, limit);

    /// <summary>Calcula o casamento do par (abre ou refaz o espaço se preciso). Grava só no arquivo do par, e só a pessoa pede.</summary>
    public Task<ParityMatchReport> RunMatchAsync(string pairId, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit) => matches.RunAsync(Require(pairId), ct, limit);

    public ModernizationPairView View(ModernizationPair pair) =>
        new(pair.Id, Project(pair.LegacyProjectId), Project(pair.ModernProjectId), pair.CreatedAt);

    private ModernizationPair? Find(string pairId) =>
        Ids.Is(pairId, ModernizationPair.IdPrefix) ? store.List().FirstOrDefault(pair => pair.Id == pairId) : null;

    private PairProject Project(string projectId) => new(projectId, workspace.DisplayNameOf(projectId), workspace.IsAuthorized(projectId));

    private void RequireAuthorized(string projectId, string role)
    {
        if (!workspace.IsAuthorized(projectId))
            throw new EngineException(ProjectNotAuthorized, $"O projeto {role} do par não está autorizado. Abra a pasta dele no Spock pelo diálogo do aplicativo.");
    }

    private static EngineException Missing() => new(NotFound, "O par de modernização não existe. Ele pode ter sido removido.");
}
