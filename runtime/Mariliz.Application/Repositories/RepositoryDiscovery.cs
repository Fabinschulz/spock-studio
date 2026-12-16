using Mariliz.Application.Execution;
using Mariliz.Application.Workspace;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

/// <param name="ProjectId">O projeto já aberto no Spock, se houver.</param>
/// <param name="Url">Um endereço de repositório informado pela pessoa (ou escolhido na lista do GitHub).</param>
/// <param name="Hint">Texto para reconhecer o projeto: <c>dono/repo</c>, o nome do projeto ou o da pasta.</param>
public sealed record RepositoryRequest(string? ProjectId, string? Url, string? Hint);

public static class ResolutionStates
{
    /// <summary>Há uma pasta local utilizável.</summary>
    public const string Ready = "ready";
    /// <summary>O repositório é conhecido, mas não há cópia local: o Spock clona.</summary>
    public const string ToClone = "to_clone";
    /// <summary>Mais de uma possibilidade: a pessoa escolhe.</summary>
    public const string NeedsChoice = "needs_choice";
    /// <summary>Nada identifica o repositório: pedir a seleção no GitHub ou o endereço.</summary>
    public const string NeedsRepository = "needs_repository";
    /// <summary>O projeto escolhido não pode ser usado (pasta removida, não é repositório).</summary>
    public const string Unavailable = "unavailable";
}

public static class ResolutionSources
{
    public const string Selected = "selected";
    public const string Registered = "registered";
    public const string Clone = "clone";
    public const string Url = "url";
}

public sealed record RepositoryCandidate(string ProjectId, string DisplayName, string? Remote, string Source, string Reason);

/// <param name="Remote">O repositório no formato <c>dono/repo</c> quando é conhecido.</param>
public sealed record RepositoryResolution(
    string State, string? Source, string? ProjectId, string? DisplayName, string? Remote, string? RemoteUrl,
    LocalRepositoryState? Local, IReadOnlyList<RepositoryCandidate> Candidates, string? Code, string? Reason);

/// <summary>
/// Decide <b>qual repositório</b> a tarefa usa, na ordem pedida: o projeto já selecionado; um projeto local que o Spock já conhece
/// (aberto antes ou clone gerenciado) e que combina com o repositório ou o texto da tarefa; senão o endereço informado, que será
/// clonado. Só olha o que já está registrado: nunca varre o computador, nunca usa a rede. Quem escolhe entre candidatos é a pessoa.
/// </summary>
public sealed class RepositoryDiscovery(WorkspaceAuthorizer workspace, LocalRepositoryInspector inspector, IFileSystem fs, string dataRoot)
{
    private const int MaxCandidates = 20;
    private const int MinHint = 3;

    public async Task<RepositoryResolution> ResolveAsync(RepositoryRequest request, CancellationToken ct)
    {
        var url = request.Url?.Trim();
        var hint = request.Hint?.Trim();
        RepositoryRemote? wanted = url is { Length: > 0 } ? RepositoryRemoteParser.Parse(url) : null;

        // A. Projeto já selecionado.
        if (request.ProjectId is { Length: > 0 } projectId && workspace.TryGetRoot(projectId, out var root))
        {
            var local = await inspector.InspectAsync(root, ct);
            if (local.State == LocalStates.Ok)
                return Ready(projectId, Source(root, ResolutionSources.Selected), local, wanted);

            // Sem endereço nem texto para procurar outra coisa, a pessoa precisa saber por que o projeto não serve.
            if (wanted is null && string.IsNullOrEmpty(hint))
                return new RepositoryResolution(ResolutionStates.Unavailable, ResolutionSources.Selected, projectId, workspace.DisplayNameOf(projectId), null, null, local, [],
                    local.State == LocalStates.DirectoryMissing ? RepositoryErrorCodes.DirectoryMissing : local.State == LocalStates.GitUnavailable ? RepositoryErrorCodes.GitUnavailable : RepositoryErrorCodes.NotGit,
                    local.Reason);
        }

        var known = await KnownAsync(ct);

        // D/C. Endereço informado: se já existe cópia local deste repositório, usa-a; senão será clonado.
        if (wanted is not null)
        {
            var matches = known.Where(item => item.Key == wanted.Key).ToList();
            if (matches.Count == 1) return await ReadyFromAsync(matches[0], wanted, ct);
            if (matches.Count > 1) return Choice(matches.Select(item => item.ToCandidate("Tem o mesmo repositório remoto.")), wanted);
            return new RepositoryResolution(ResolutionStates.ToClone, ResolutionSources.Url, null, wanted.Name, wanted.FullName, wanted.CloneUrl, null, [], null, null);
        }

        // B. Texto da tarefa (dono/repo, nome do projeto ou da pasta).
        if (!string.IsNullOrEmpty(hint))
        {
            if (RepositoryRemoteParser.TryParse(hint, out var fromHint, out _) && fromHint is not null)
                return await ResolveAsync(request with { Url = fromHint.CloneUrl, Hint = null }, ct);

            var scored = known.Select(item => (Item: item, Score: Score(item, hint))).Where(pair => pair.Score > 0).OrderByDescending(pair => pair.Score).ToList();
            if (scored.Count > 0)
            {
                var best = scored[0].Score;
                var top = scored.Where(pair => pair.Score == best).ToList();
                if (top.Count == 1 && best >= 3) return await ReadyFromAsync(top[0].Item, null, ct);
                return Choice(scored.Take(MaxCandidates).Select(pair => pair.Item.ToCandidate(pair.Score >= 3 ? "Combina com o texto da tarefa." : "Combina em parte com o texto da tarefa.")), null);
            }
        }
        else if (known.Count > 0)
        {
            // Sem endereço, sem texto: os projetos que a pessoa já abriu, para escolher (não é uma varredura: só o que ela mesma registrou).
            return Choice(known.Take(MaxCandidates).Select(item => item.ToCandidate("Projeto já aberto no Spock.")), null);
        }

        return new RepositoryResolution(ResolutionStates.NeedsRepository, null, null, null, null, null, null, [], null,
            "Não encontrei o repositório. Escolha um da sua conta do GitHub ou informe o endereço (por exemplo https://github.com/organizacao/projeto.git).");
    }

    private RepositoryResolution Ready(string projectId, string source, LocalRepositoryState local, RepositoryRemote? wanted) =>
        new(ResolutionStates.Ready, source, projectId, workspace.DisplayNameOf(projectId), NameOf(local.Remote) ?? wanted?.FullName, local.Remote, local, [], null, null);

    private async Task<RepositoryResolution> ReadyFromAsync(Known item, RepositoryRemote? wanted, CancellationToken ct)
    {
        workspace.TryGetRoot(item.ProjectId, out var root);
        var local = await inspector.InspectAsync(root, ct);
        if (local.State != LocalStates.Ok)
            return new RepositoryResolution(ResolutionStates.Unavailable, item.Source, item.ProjectId, item.DisplayName, NameOf(item.Remote), item.Remote, local, [],
                local.State == LocalStates.DirectoryMissing ? RepositoryErrorCodes.DirectoryMissing : RepositoryErrorCodes.NotGit, local.Reason);
        return Ready(item.ProjectId, item.Source, local, wanted);
    }

    private static RepositoryResolution Choice(IEnumerable<RepositoryCandidate> candidates, RepositoryRemote? wanted) =>
        new(ResolutionStates.NeedsChoice, null, null, null, wanted?.FullName, wanted?.CloneUrl, null, [.. candidates], null,
            "Mais de um projeto pode ser o que você quer. Escolha um.");

    // Os projetos que o motor já conhece, com o remoto de cada um. Pastas que sumiram ficam de fora (não há o que usar).
    private async Task<IReadOnlyList<Known>> KnownAsync(CancellationToken ct)
    {
        var known = new List<Known>();
        foreach (var project in workspace.Projects())
        {
            if (!workspace.TryGetRoot(project.ProjectId, out var root) || !fs.DirectoryExists(root)) continue;
            var remote = await inspector.RemoteOfAsync(root, ct);
            known.Add(new Known(project.ProjectId, project.DisplayName, remote, RepositoryRemoteParser.KeyOf(remote), Source(root, ResolutionSources.Registered), Path.GetFileName(root)));
        }
        return known;
    }

    private string Source(string root, string otherwise) =>
        root.StartsWith(Path.Combine(dataRoot, ManagedCloneService.Folder) + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? ResolutionSources.Clone
            : otherwise;

    // 4: dono/repo igual; 3: nome do repositório, do projeto ou da pasta igual; 1: contém (só a partir de 3 letras).
    private static int Score(Known item, string hint)
    {
        var name = NameOf(item.Remote);
        if (name is not null && name.Equals(hint, StringComparison.OrdinalIgnoreCase)) return 4;
        var repoName = name?[(name.LastIndexOf('/') + 1)..];
        if (Same(repoName, hint) || Same(item.DisplayName, hint) || Same(item.Folder, hint)) return 3;
        if (hint.Length < MinHint) return 0;
        return Contains(name, hint) || Contains(item.DisplayName, hint) || Contains(item.Folder, hint) ? 1 : 0;
    }

    private static bool Same(string? left, string right) => left is not null && left.Equals(right, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(string? text, string hint) => text is not null && text.Contains(hint, StringComparison.OrdinalIgnoreCase);

    /// <summary>"dono/repo" a partir do endereço sem credencial.</summary>
    public static string? NameOf(string? remoteUrl)
    {
        if (remoteUrl is null || !Uri.TryCreate(remoteUrl, UriKind.Absolute, out var uri)) return null;
        var path = uri.AbsolutePath.Trim('/');
        return path.Length == 0 ? null : path;
    }

    private sealed record Known(string ProjectId, string DisplayName, string? Remote, string? Key, string Source, string Folder)
    {
        public RepositoryCandidate ToCandidate(string reason) => new(ProjectId, DisplayName, NameOf(Remote), Source, reason);
    }
}
