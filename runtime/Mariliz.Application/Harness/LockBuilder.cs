using Mariliz.Application.Execution;
using Mariliz.Core.Discovery;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Harness;

// O plano o prevê e a aplicação o grava a partir do que aconteceu, mas o arquivo é escrito por uma só regra: se a previsão e a gravação divergissem, o plano seguinte mostraria uma atualização do lock que nunca termina.
public static class LockBuilder
{
    /// <returns><c>null</c> quando o conteúdo depende da instalação da estrutura de especificação, ainda pendente.</returns>
    public static string? Build(ComposeResult composed, IReadOnlyList<FileChange> changes, ManagedLockFile? existing, SpecificationStatus specification, bool specificationPending)
    {
        if (specificationPending) return null;

        var desired = Desired(composed);
        var entries = changes
            .Where(change => !HarnessNaming.IsDeclaration(change.Path) && desired.ContainsKey(change.Path))
            .SelectMany(change => EntriesFor(change, desired[change.Path], existing));
        return Write(composed, entries, specification);
    }

    internal static string BuildFromOutcomes(ComposeResult composed, IReadOnlyDictionary<string, FileOutcome> outcomes, ManagedLockFile? existing, SpecificationStatus specification)
    {
        var desired = Desired(composed);
        var written = outcomes
            .Where(pair => !HarnessNaming.IsDeclaration(pair.Key) && desired.ContainsKey(pair.Key))
            .SelectMany(pair => EntriesFromOutcome(pair.Key, desired[pair.Key], pair.Value, existing));

        // O que a aplicação já gerenciava e esta execução não tocou (remoção não aprovada) continua registrado.
        var untouched = (existing?.ManagedFiles ?? []).Where(prior => !desired.ContainsKey(prior.Path) && !outcomes.ContainsKey(prior.Path));
        return Write(composed, written.Concat(untouched), specification);
    }

    // A declaração é da pessoa depois de criada: nunca entra como gerenciado. A saída do hook do settings.json ("release") também não: depois dela o arquivo não tem mais nada gerenciado.
    private static Dictionary<string, DesiredFile> Desired(ComposeResult composed) =>
        composed.Files.Where(f => f.Mode != "release").ToDictionary(f => f.Path, StringComparer.Ordinal);

    private static readonly (string Path, string Session, string Prompt, string? Stop)[] LauncherHookFiles =
    [
        (Catalog.PathSettings, Catalog.HookSession, Catalog.HookPrompt, Catalog.HookStop),
        (Catalog.PathCodexHooks, Catalog.HookCodexSession, Catalog.HookCodexPrompt, Catalog.HookCodexStop)
    ];

    private static string Write(ComposeResult composed, IEnumerable<ManagedLockFile.ManagedFileEntry> entries, SpecificationStatus specification)
    {
        // Só uma instalação verificada da estrutura de especificação é registrada.
        var installed = specification.State == SpecificationState.Installed;
        var lockFile = new ManagedLockFile
        {
            Engine = BuildInfo.Version,
            AiEnvironment = composed.AiEnvironment,
            Specification = new ManagedLockFile.SpecificationSection
            {
                Version = installed ? specification.Version ?? "" : "",
                ContentHash = installed ? specification.ComputedHash ?? "" : ""
            }
        };
        lockFile.ManagedFiles.AddRange(entries);

        var components = lockFile.ManagedFiles.Select(f => f.Component).ToList();
        // Num arquivo de hooks mesclado, o dono registrado é um só; os outros hooks do Spock nele entram pelo conteúdo.
        foreach (var (path, session, prompt, stop) in LauncherHookFiles)
        {
            if (composed.Files.FirstOrDefault(f => f.Path == path && f.Mode == "merge") is not { } merged) continue;
            if (SettingsMerger.HasSession(merged.Content)) components.Add(session);
            if (SettingsMerger.HasPrompt(merged.Content)) components.Add(prompt);
            if (stop is not null && SettingsMerger.HasStop(merged.Content)) components.Add(stop);
        }
        foreach (var file in composed.Files.Where(f => f.Path == Catalog.PathCursorHooks && f.Mode == "merge"))
        {
            if (CursorHooksMerger.HasSession(file.Content)) components.Add(Catalog.HookCursorSession);
            if (CursorHooksMerger.HasStop(file.Content)) components.Add(Catalog.HookCursorStop);
        }
        foreach (var id in components.Distinct())
        {
            var component = Catalog.Find(id);
            var reference = composed.Files.FirstOrDefault(file => file.ComponentId == id && file.Reference is not null)?.Reference;
            lockFile.Components.Add(new()
            {
                Id = id,
                Kind = (component?.Kind ?? ComponentKind.Rule).ToString().ToLowerInvariant(),
                Version = ComponentVersion(id, component, installed ? specification.Version : null),
                Reference = reference is null ? null : ManagedLockFile.ReferenceSection.From(reference)
            });
        }
        return lockFile.ToYaml();
    }

    // Um arquivo com mais de um trecho do Spock registra um por trecho, cada um com o hash do trecho e o componente dele.
    private static IEnumerable<ManagedLockFile.ManagedFileEntry> EntriesFor(FileChange change, DesiredFile desired, ManagedLockFile? existing)
    {
        if (desired.Parts is { Count: > 1 } parts)
        {
            return change.Action switch
            {
                ChangeAction.Preserve when change.Origin == DecisionOrigins.Existing =>
                    [Entry(change.Path, desired.ComponentId, "kept", change.BeforeHash ?? "")],
                ChangeAction.Create or ChangeAction.Update or ChangeAction.Preserve => PartEntries(change.Path, desired, parts),
                ChangeAction.Conflict => existing?.ManagedFiles.Where(e => e.Path == change.Path) ?? [],
                _ => []
            };
        }
        return EntryFor(change, desired, existing) is { } single ? [single] : [];
    }

    private static IEnumerable<ManagedLockFile.ManagedFileEntry> EntriesFromOutcome(string path, DesiredFile desired, FileOutcome outcome, ManagedLockFile? existing)
    {
        if (desired.Parts is { Count: > 1 } parts)
        {
            return outcome.Kind switch
            {
                OutcomeKind.Written or OutcomeKind.Preserved => PartEntries(path, desired, parts),
                OutcomeKind.Kept => [Entry(path, desired.ComponentId, "kept", outcome.Hash ?? "")],
                OutcomeKind.NotApplied => existing?.ManagedFiles.Where(e => e.Path == path) ?? [],
                _ => []
            };
        }
        return EntryFromOutcome(path, desired, outcome, existing) is { } single ? [single] : [];
    }

    private static IEnumerable<ManagedLockFile.ManagedFileEntry> PartEntries(string path, DesiredFile desired, IReadOnlyList<RegionPart> parts) =>
        parts.Select(part => ManagedRegion.Extract(desired.Mode, part.Region, desired.Content) is { } region
            ? new ManagedLockFile.ManagedFileEntry { Path = path, Component = part.ComponentId, Mode = desired.Mode, Region = part.Region, Sha256 = ManagedRegion.Hash(region) }
            : null).OfType<ManagedLockFile.ManagedFileEntry>();

    private static ManagedLockFile.ManagedFileEntry? EntryFor(FileChange change, DesiredFile desired, ManagedLockFile? existing) =>
        change.Action switch
        {
            ChangeAction.Create or ChangeAction.Update => Entry(change.Path, desired, desired.Mode, change.AfterHash ?? ""),
            ChangeAction.Preserve when change.Origin == DecisionOrigins.Existing => Entry(change.Path, desired.ComponentId, "kept", change.BeforeHash ?? ""),
            ChangeAction.Preserve => Entry(change.Path, desired, desired.Mode, change.AfterHash ?? ""),
            // Resolvido na aplicação: se mantido, registra-se como "kept" naquele momento.
            ChangeAction.Conflict => existing?.ManagedFiles.FirstOrDefault(e => e.Path == change.Path),
            _ => null
        };

    private static ManagedLockFile.ManagedFileEntry? EntryFromOutcome(string path, DesiredFile desired, FileOutcome outcome, ManagedLockFile? existing) =>
        outcome.Kind switch
        {
            OutcomeKind.Written or OutcomeKind.Preserved => Entry(path, desired, desired.Mode, outcome.Hash ?? ""),
            OutcomeKind.Kept => Entry(path, desired.ComponentId, "kept", outcome.Hash ?? ""),
            OutcomeKind.NotApplied => existing?.ManagedFiles.FirstOrDefault(e => e.Path == path),
            _ => null
        };

    private static ManagedLockFile.ManagedFileEntry Entry(string path, string component, string mode, string hash) =>
        new() { Path = path, Component = component, Mode = mode, Sha256 = hash };

    // Num trecho, o arquivo inteiro é da pessoa: o registro guarda o hash do trecho, que é o que o próximo plano compara.
    private static ManagedLockFile.ManagedFileEntry Entry(string path, DesiredFile desired, string mode, string fileHash) =>
        ManagedRegion.IsRegionMode(mode) && ManagedRegion.Extract(mode, desired.Region!, desired.Content) is { } region
            ? new() { Path = path, Component = desired.ComponentId, Mode = mode, Region = desired.Region, Sha256 = ManagedRegion.Hash(region) }
            : Entry(path, desired.ComponentId, mode, fileHash);

    // A estrutura de especificação é externa: a versão é a da instalação verificada, nunca um valor fixo do catálogo.
    private static string ComponentVersion(string id, CatalogComponent? component, string? installedSpecification) =>
        id == Catalog.SpecificationStructure ? installedSpecification ?? "" : component?.Version ?? Catalog.ComponentVersion;
}
