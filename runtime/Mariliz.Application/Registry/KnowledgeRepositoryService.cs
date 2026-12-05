using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Registry;

/// <param name="Code"><c>item-key</c>, <c>secret</c> ou <c>size</c>.</param>
public sealed record RepositoryFinding(string Code, string Message, string? Match);

/// <param name="Placement"><c>absent</c> (nada gravado), <c>current</c> (já está lá, igual) ou <c>conflict</c> (há outro conteúdo no mesmo caminho).</param>
public sealed record KnowledgePublishPlan(
    string EntryId, string Path, string Content, string Sha256, string Placement, IReadOnlyList<RepositoryFinding> Findings);

/// <param name="State"><c>published</c>, <c>changed</c>, <c>outdated</c>, <c>new</c>, <c>imported</c> ou <c>invalid</c>.</param>
public sealed record RepositoryFileStatus(string Path, string State, string? EntryId, string? Kind, string? Title, string? Reason);

public sealed record KnowledgeRepositoryStatus(string Folder, IReadOnlyList<RepositoryFileStatus> Files);

public sealed record KnowledgeImportSkip(string Path, string Reason);

public sealed record KnowledgeImportResult(int Found, IReadOnlyList<KnowledgeEntry> Proposed, IReadOnlyList<KnowledgeImportSkip> Skipped);

/// <summary>
/// O conhecimento aprovado que viaja com o clone (DD-PB-5): a pessoa vê o arquivo exato, aprova a gravação ligada ao hash dele e o motor
/// escreve só em <c>.spock/knowledge/</c>, sem sobrescrever o que outra pessoa mudou. O caminho de volta é o de uma proposta: o que
/// chega por um clone vira candidato e só vale depois que a pessoa daquela máquina aprova. O que cita item de integração fica fora do
/// repositório, na pasta de dados.
/// </summary>
public sealed class KnowledgeRepositoryService(
    WorkspaceAuthorizer workspace,
    IKnowledgeStore store,
    IProjectFilesFactory files,
    Func<string, ProjectIdentity> identity,
    KnowledgeRegistryService registry,
    IAuditLog audit)
{
    public const string RepositorySource = "repository";
    public const int MaxFiles = 200;
    public const int MaxImported = 50;

    private readonly object _gate = new();

    public KnowledgePublishPlan Plan(string projectId, string entryId)
    {
        var (project, folder) = Open(projectId);
        var entry = ValidEntry(projectId, entryId);
        var content = KnowledgeRepositoryFile.Render(entry);
        var path = $"{folder}/{KnowledgeRepositoryFile.FileName(entry.Id)}";
        var existing = project.ReadBytes(path);
        var placement = existing is null ? "absent" : Encoding.UTF8.GetString(existing) == content ? "current" : "conflict";
        return new KnowledgePublishPlan(entry.Id, path, content, KnowledgeRepositoryFile.Sha256(content), placement, Findings(projectId, entry, content));
    }

    public KnowledgePublishPlan Publish(string projectId, string entryId, string sha256)
    {
        lock (_gate)
        {
            var plan = Plan(projectId, entryId);
            if (plan.Findings.Count > 0)
                throw new EngineException("KNOWLEDGE_REPOSITORY_BLOCKED", plan.Findings[0].Message);
            // A pessoa aprovou o arquivo que viu: outro conteúdo (texto mudou, pasta de outro nome) pede uma nova conferência.
            if (!string.Equals(plan.Sha256, sha256, StringComparison.Ordinal))
                throw new EngineException("KNOWLEDGE_REPOSITORY_CHANGED", "O arquivo mudou depois que você o viu. Confira de novo antes de gravar.");
            if (plan.Placement == "current") return plan;
            if (plan.Placement == "conflict")
                throw new EngineException("KNOWLEDGE_REPOSITORY_CONFLICT", "Já existe um arquivo com outro conteúdo neste caminho. O Spock não sobrescreve o que outra pessoa mudou.");

            var (project, _) = Open(projectId);
            var bytes = Encoding.UTF8.GetBytes(plan.Content);
            if (!PathGuard.TryNormalize(plan.Path, out var normalized, out _) || !ManagedScope.IsWritable(normalized))
                throw new EngineException("KNOWLEDGE_REPOSITORY_BLOCKED", "O Spock não pode gravar neste caminho.");
            project.WriteAtomic(normalized, bytes);
            if (project.ReadBytes(normalized) is not { } written || !written.AsSpan().SequenceEqual(bytes))
                throw new EngineException("KNOWLEDGE_REPOSITORY_FAILED", "A gravação não foi confirmada na leitura de volta.");
            audit.Record(AuditActions.KnowledgePublished, new JsonObject
            {
                ["projectId"] = projectId, ["entryId"] = plan.EntryId, ["path"] = plan.Path, ["sha256"] = plan.Sha256
            });
            return plan with { Placement = "current" };
        }
    }

    /// <summary>Apaga o arquivo que o Spock gravou. Um arquivo que alguém editou depois não é apagado: é dessa pessoa.</summary>
    public string Unpublish(string projectId, string entryId)
    {
        lock (_gate)
        {
            var (project, folder) = Open(projectId);
            var entry = Known(projectId, entryId);
            var path = $"{folder}/{KnowledgeRepositoryFile.FileName(entry.Id)}";
            var existing = project.ReadBytes(path)
                ?? throw new EngineException("KNOWLEDGE_NOT_FOUND", "Este conhecimento não tem arquivo no repositório.");
            if (Encoding.UTF8.GetString(existing) != KnowledgeRepositoryFile.Render(entry))
                throw new EngineException("KNOWLEDGE_REPOSITORY_CONFLICT", "O arquivo foi editado depois de gravado. Apague-o pelo git, se for o caso.");
            project.Delete(path);
            project.PruneEmptyDirectories(folder);
            audit.Record(AuditActions.KnowledgeUnpublished, new JsonObject { ["projectId"] = projectId, ["entryId"] = entry.Id, ["path"] = path });
            return path;
        }
    }

    public KnowledgeRepositoryStatus Status(string projectId)
    {
        var (project, folder) = Open(projectId);
        var all = store.List(projectId);
        var result = new List<RepositoryFileStatus>();
        foreach (var path in project.EnumerateFiles(folder, 1).Where(item => item.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.Ordinal).Take(MaxFiles))
        {
            var bytes = project.ReadBytes(path);
            if (bytes is null) continue;
            if (bytes.Length > KnowledgeRepositoryFile.MaxBytes)
            {
                result.Add(new RepositoryFileStatus(path, "invalid", null, null, null, $"O arquivo passa de {KnowledgeRepositoryFile.MaxBytes / 1024} KB."));
                continue;
            }

            var content = Encoding.UTF8.GetString(bytes);
            var (parsed, reason) = KnowledgeRepositoryFile.Parse(content);
            if (parsed is null)
            {
                result.Add(new RepositoryFileStatus(path, "invalid", null, null, null, reason));
                continue;
            }

            var known = all.FirstOrDefault(item => item.Id == parsed.Id);
            if (known is not null)
            {
                var same = content == KnowledgeRepositoryFile.Render(known);
                var state = !same ? "changed" : known.State == KnowledgeStates.Valid ? "published" : "outdated";
                result.Add(new RepositoryFileStatus(path, state, known.Id, known.Kind, known.Title, null));
            }
            else if (all.Any(item => item.Origin.Source == RepositorySource && item.Origin.RunId == parsed.Id))
                result.Add(new RepositoryFileStatus(path, "imported", null, parsed.Kind, parsed.Title, null));
            else
                result.Add(new RepositoryFileStatus(path, "new", null, parsed.Kind, parsed.Title, null));
        }

        // O nome do arquivo leva o id, que é sorteado: quem ordena pelo título mantém a lista igual de uma leitura para outra.
        var ordered = result.OrderBy(file => StateRank(file.State)).ThenBy(file => file.Title ?? file.Path, StringComparer.Ordinal).ThenBy(file => file.Path, StringComparer.Ordinal);
        return new KnowledgeRepositoryStatus(folder, [.. ordered]);
    }

    private static int StateRank(string state) => state switch
    {
        "published" or "changed" or "outdated" => 0,
        "new" => 1,
        "imported" => 2,
        _ => 3
    };

    /// <summary>Traz os arquivos novos da pasta como candidatos. Nada vale até a pessoa aprovar, e o que não passa na conferência do registro fica de fora com o motivo.</summary>
    public KnowledgeImportResult Import(string projectId)
    {
        lock (_gate)
        {
            var (project, _) = Open(projectId);
            var fresh = Status(projectId).Files.Where(file => file.State == "new").Take(MaxImported).ToList();
            var proposed = new List<KnowledgeEntry>();
            var skipped = new List<KnowledgeImportSkip>();
            foreach (var file in fresh)
            {
                var (parsed, reason) = KnowledgeRepositoryFile.Parse(project.ReadText(file.Path));
                if (parsed is null)
                {
                    skipped.Add(new KnowledgeImportSkip(file.Path, reason ?? "Arquivo ilegível."));
                    continue;
                }

                try
                {
                    // Sem modelo e sem aprovação: entra como candidato da pessoa que clonou, com a origem apontando o arquivo.
                    proposed.Add(registry.Propose(projectId, parsed.Kind, parsed.Title, parsed.Text, parsed.Anchors,
                        new KnowledgeOrigin(RepositorySource, parsed.Id, null)));
                }
                catch (Exception ex) when (ex is EngineException or ParamException)
                {
                    skipped.Add(new KnowledgeImportSkip(file.Path, ex.Message));
                }
            }

            audit.Record(AuditActions.KnowledgeImported, new JsonObject
            {
                ["projectId"] = projectId, ["found"] = fresh.Count, ["proposed"] = proposed.Count, ["skipped"] = skipped.Count
            });
            return new KnowledgeImportResult(fresh.Count, proposed, skipped);
        }
    }

    private IReadOnlyList<RepositoryFinding> Findings(string projectId, KnowledgeEntry entry, string content)
    {
        var findings = new List<RepositoryFinding>();
        if (Encoding.UTF8.GetByteCount(content) > KnowledgeRepositoryFile.MaxBytes)
            findings.Add(new RepositoryFinding("size", $"O arquivo passa de {KnowledgeRepositoryFile.MaxBytes / 1024} KB.", null));
        if (SecretScanner.ContainsSecret(content))
            findings.Add(new RepositoryFinding("secret", "O texto parece conter um segredo. Ele não vai para o repositório.", null));
        // O que cita item de integração fica na pasta de dados: o repositório é lido por quem não tem a integração.
        foreach (var prefix in identity(projectId).ItemKeyPrefixes)
            foreach (Match key in Regex.Matches(entry.Title + "\n" + entry.Text, $@"(?<![A-Za-z0-9]){Regex.Escape(prefix)}-\d+\b"))
                findings.Add(new RepositoryFinding("item-key", "O texto cita a chave de um item de integração. Esse conhecimento fica na pasta de dados, não no repositório.", key.Value));
        return findings;
    }

    private KnowledgeEntry ValidEntry(string projectId, string entryId)
    {
        var entry = Known(projectId, entryId);
        if (entry.State != KnowledgeStates.Valid)
            throw new EngineException("KNOWLEDGE_STATE", $"Só se grava no repositório um conhecimento válido; este está '{entry.State}'.");
        if (entry.Origin.Source == RepositorySource)
            throw new EngineException("KNOWLEDGE_REPOSITORY_ORIGIN", "Este conhecimento veio de um arquivo do repositório; o arquivo original já está lá.");
        return entry;
    }

    private KnowledgeEntry Known(string projectId, string entryId)
    {
        try
        {
            var found = store.Get(projectId, entryId);
            if (found is not null && found.ProjectId == projectId) return found;
        }
        catch (EngineException)
        {
            // O id vem do cliente e vira nome de arquivo: formato inválido é "não existe".
        }

        throw new EngineException("KNOWLEDGE_NOT_FOUND", "Conhecimento não encontrado.");
    }

    private (IProjectFiles Project, string Folder) Open(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var project = files.Open(workspace.RequireRoot(projectId));
        return (project, HarnessNaming.Detect(project.FileExists, project.DirectoryExists).KnowledgeFolder);
    }
}
