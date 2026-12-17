using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Intelligence;

public sealed record CarryWrite(string Path, byte[] Content);

/// <param name="Applied">Há Harness aplicado na origem (existe o lock); sem ele não há plano.</param>
public sealed record CarryPlan(bool Applied, IReadOnlyList<CarryItem> Items, IReadOnlyList<CarryWrite> Writes);

/// <summary>
/// Compara a inteligência que o Spock aplicou na pasta do projeto (o que o <c>spock.lock</c> registra, com o hash de cada arquivo ou trecho)
/// com a pasta da tarefa e decide, por item, o que gravar. Mesma regra de três vias do plano do Harness: lock da origem como base, o que a
/// tarefa tem agora e o que o Spock quer. Só lê; quem grava é o <see cref="HarnessCarryService"/>. O que a pessoa editou à mão, de
/// um lado ou de outro, nunca é sobrescrito, e o que tem segredo ou caminho desta máquina nunca é levado.
/// </summary>
public static class HarnessCarryPlanner
{
    public static CarryPlan Plan(IProjectFiles source, IProjectFiles target)
    {
        var naming = source.Naming();
        if (!source.FileExists(naming.Lock) || ManagedLockFile.Read(source) is not { } sourceLock)
            return new CarryPlan(false, [], []);

        var targetNaming = target.Naming();
        var targetLock = ManagedLockFile.Read(target);
        var items = new List<CarryItem>();
        var writes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var retained = new List<ManagedLockFile.ManagedFileEntry>();
        var mergedHooks = new HashSet<string>(StringComparer.Ordinal);

        string? TargetText(string path) => writes.TryGetValue(path, out var planned) ? Encoding.UTF8.GetString(planned) : target.ReadText(path);
        void Put(string path, string text) => writes[path] = new UTF8Encoding(false).GetBytes(text);

        foreach (var entry in sourceLock.ManagedFiles.OrderBy(e => e.Path, StringComparer.Ordinal).ThenBy(e => e.Region, StringComparer.Ordinal))
        {
            var path = entry.Path;
            var category = IntelligencePolicy.Classify(path);
            CarryItem Item(string action, string? reason = null) => new(path, category, entry.Component, action, reason);

            if (!PathGuard.TryNormalize(path, out path, out _) || !ManagedScope.IsWritable(path))
            {
                items.Add(Item(CarryActions.Excluded, "fora do que o Spock gerencia"));
                continue;
            }
            if (!IntelligencePolicy.IsShareable(category))
            {
                items.Add(Item(CarryActions.Excluded, "estado local: não é versionado"));
                continue;
            }
            if (entry.Mode == "kept")
            {
                items.Add(Item(CarryActions.Kept, "a versão da equipe foi mantida no último plano; não é conteúdo do Spock"));
                continue;
            }

            var status = HarnessStatusService.FileStatus(source, entry).State;
            if (status != "intact")
            {
                items.Add(Item(CarryActions.Modified, status == "missing" ? "o arquivo não está mais na pasta do projeto" : "foi editado depois do Spock; aplique de novo pelo Configurar para voltar a gerenciá-lo"));
                continue;
            }

            if (ManagedRegion.IsRegionMode(entry.Mode)) PlanRegion(entry, path, Item);
            else if (entry.Mode == "merge") PlanMerge(entry, path, Item);
            else PlanFile(entry, path, Item);
        }

        PlanDeclaration(naming.Declaration);
        PlanLock();

        return new CarryPlan(true, [.. items.OrderBy(item => item.Path, StringComparer.Ordinal)], [.. writes.Select(pair => new CarryWrite(pair.Key, pair.Value))]);

        void PlanRegion(ManagedLockFile.ManagedFileEntry entry, string path, Func<string, string?, CarryItem> item)
        {
            var region = entry.Region ?? "";
            var content = ManagedRegion.Extract(entry.Mode, region, source.ReadText(path) ?? "")!;
            if (IntelligencePolicy.UnsafeReason(content) is { } unsafeReason) { items.Add(item(CarryActions.Blocked, unsafeReason)); return; }

            var text = TargetText(path) ?? "";
            string? current;
            try
            {
                current = ManagedRegion.Extract(entry.Mode, region, text);
            }
            catch (FormatException ex)
            {
                items.Add(item(CarryActions.Conflict, $"o arquivo da tarefa não aceita o trecho com segurança: {ex.Message}"));
                return;
            }

            if (current is null)
            {
                Put(path, ManagedRegion.Upsert(entry.Mode, region, text, content));
                Keep(entry, item(CarryActions.Carry, null));
            }
            else if (ManagedRegion.Hash(current) == entry.Sha256) Keep(entry, item(CarryActions.Reused, null));
            else if (OwnedByOlderSpock(path, region, ManagedRegion.Hash(current)))
            {
                Put(path, ManagedRegion.Upsert(entry.Mode, region, text, content));
                Keep(entry, item(CarryActions.Update, null));
            }
            else items.Add(item(CarryActions.Conflict, "o trecho do Spock neste arquivo foi editado na tarefa; a edição foi mantida"));
        }

        void PlanFile(ManagedLockFile.ManagedFileEntry entry, string path, Func<string, string?, CarryItem> item)
        {
            var bytes = source.ReadBytes(path)!;
            if (IntelligencePolicy.UnsafeReason(Encoding.UTF8.GetString(bytes)) is { } unsafeReason) { items.Add(item(CarryActions.Blocked, unsafeReason)); return; }

            var current = target.ReadBytes(path);
            if (current is null)
            {
                writes[path] = bytes;
                Keep(entry, item(CarryActions.Carry, null));
            }
            else if (Hashing.Sha256(current) == entry.Sha256) Keep(entry, item(CarryActions.Reused, null));
            else if (OwnedByOlderSpock(path, null, Hashing.Sha256(current)))
            {
                writes[path] = bytes;
                Keep(entry, item(CarryActions.Update, null));
            }
            else items.Add(item(CarryActions.Conflict, "o arquivo foi editado na tarefa depois do Spock; a edição foi mantida"));
        }

        // Os hooks do Spock dividem o arquivo com os da equipe: leva só os do Spock, pelos mesmos mesclantes do Configurar, e o resto do
        // arquivo da tarefa fica como está. Um arquivo com mais de uma entrada (vários componentes) é composto uma vez só.
        void PlanMerge(ManagedLockFile.ManagedFileEntry entry, string path, Func<string, string?, CarryItem> item)
        {
            if (!mergedHooks.Add(path)) { Keep(entry, item(CarryActions.Reused, null)); return; }
            var sourceText = source.ReadText(path) ?? "";
            var currentText = TargetText(path);
            var (merged, error) = MergeSpockHooks(path, sourceText, currentText, source.Naming());
            if (merged is null) { items.Add(item(CarryActions.Conflict, error ?? "o arquivo da tarefa não aceita a mesclagem dos hooks")); return; }
            if (IntelligencePolicy.UnsafeReason(merged) is { } unsafeReason) { items.Add(item(CarryActions.Blocked, unsafeReason)); return; }

            if (currentText is not null && merged == currentText) Keep(entry, item(CarryActions.Reused, null));
            else
            {
                Put(path, merged);
                Keep(entry, item(currentText is null ? CarryActions.Carry : CarryActions.Update, null));
            }
        }

        // A declaração é da equipe depois de criada: vai quando a tarefa não tem, e nunca troca a que tem.
        void PlanDeclaration(string declaration)
        {
            var declared = IntelligencePolicy.Classify(declaration);
            var bytes = source.ReadBytes(declaration);
            if (bytes is null) return;
            var current = target.ReadBytes(targetNaming.Declaration);
            if (current is not null)
            {
                items.Add(new CarryItem(declaration, declared, Catalog.ConfigDeclaration,
                    current.AsSpan().SequenceEqual(bytes) ? CarryActions.Reused : CarryActions.Kept,
                    current.AsSpan().SequenceEqual(bytes) ? null : "a declaração da equipe na tarefa é diferente da da pasta do projeto; a da tarefa foi mantida"));
                return;
            }
            var (config, error) = DeclaredConfig.TryRead(source);
            if (config is null && error is not null)
            {
                items.Add(new CarryItem(declaration, declared, Catalog.ConfigDeclaration, CarryActions.Blocked, error));
                return;
            }
            if (IntelligencePolicy.UnsafeReason(Encoding.UTF8.GetString(bytes)) is { } unsafeReason)
            {
                items.Add(new CarryItem(declaration, declared, Catalog.ConfigDeclaration, CarryActions.Blocked, unsafeReason));
                return;
            }
            writes[targetNaming.Declaration] = bytes;
            items.Add(new CarryItem(declaration, declared, Catalog.ConfigDeclaration, CarryActions.Carry, null));
        }

        // O lock da tarefa descreve o que a tarefa tem: as entradas levadas e reaproveitadas, mais o que ela já registrava e o Spock não tocou.
        // O que foi descartado (editado à mão, local, bloqueado) não entra: o lock nunca promete um arquivo que a branch não tem.
        void PlanLock()
        {
            var hasAnyWrite = writes.Count > 0;
            var lockPath = targetNaming.Lock;
            var next = new ManagedLockFile
            {
                Schema = sourceLock.Schema,
                Engine = sourceLock.Engine,
                AiEnvironment = sourceLock.AiEnvironment
            };
            var covered = retained.Select(e => (e.Path, e.Region ?? "")).ToHashSet();
            // Conflito: o arquivo da tarefa é o que vale, então o registro que a tarefa já tinha para ele continua.
            foreach (var prior in targetLock?.ManagedFiles ?? [])
                if (!covered.Contains((prior.Path, prior.Region ?? ""))) next.ManagedFiles.Add(prior);
            next.ManagedFiles.AddRange(retained);

            var owners = next.ManagedFiles.Select(e => e.Component).ToHashSet(StringComparer.Ordinal);
            var sourceOwners = sourceLock.ManagedFiles.Select(e => e.Component).ToHashSet(StringComparer.Ordinal);
            var anyMerge = retained.Any(e => e.Mode == "merge");
            foreach (var component in sourceLock.Components)
            {
                // Hooks que dividem um arquivo mesclado não têm arquivo próprio: acompanham o arquivo. A estrutura de especificação é do
                // instalador oficial e nunca é levada.
                var rides = !sourceOwners.Contains(component.Id) && component.Id != Catalog.SpecificationStructure && anyMerge;
                if (owners.Contains(component.Id) || rides) next.Components.Add(component);
            }
            foreach (var prior in targetLock?.Components ?? [])
                if (next.Components.All(c => c.Id != prior.Id)) next.Components.Add(prior);

            if (next.ManagedFiles.Count == 0) return;
            var yaml = next.ToYaml();
            var current = target.ReadText(lockPath);
            if (current is not null && Normalize(current) == Normalize(yaml))
            {
                items.Add(new CarryItem(lockPath, IntelligenceCategories.Declaration, Catalog.ConfigDeclaration, CarryActions.Reused, null));
                return;
            }
            if (!hasAnyWrite && current is not null && targetLock is not null && retained.All(e => IsReused(e))) return;
            Put(lockPath, yaml);
            items.Add(new CarryItem(lockPath, IntelligenceCategories.Declaration, Catalog.ConfigDeclaration, current is null ? CarryActions.Carry : CarryActions.Update, null));
        }

        bool IsReused(ManagedLockFile.ManagedFileEntry entry) =>
            items.Any(i => i.Path == entry.Path && i.Component == entry.Component && i.Action == CarryActions.Reused);

        void Keep(ManagedLockFile.ManagedFileEntry entry, CarryItem item)
        {
            retained.Add(entry);
            items.Add(item);
        }

        // A tarefa tem a versão que o próprio lock dela registra: ninguém a editou, então o Spock pode atualizá-la.
        bool OwnedByOlderSpock(string path, string? region, string currentHash) =>
            targetLock?.ManagedFiles.Any(e => e.Path == path && (e.Region ?? "") == (region ?? "") && e.Sha256 == currentHash) == true;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");

    // O arquivo de hooks do destino com os hooks do Spock que a origem tem, e nada além.
    private static (string? Content, string? Error) MergeSpockHooks(string path, string sourceText, string? currentText, HarnessNaming naming)
    {
        var text = currentText;
        switch (path)
        {
            case Catalog.PathCursorHooks:
                if (CursorHooksMerger.HasSession(sourceText)) { var (m, e) = CursorHooksMerger.MergeSession(text); if (m is null) return (null, e); text = m; }
                if (CursorHooksMerger.HasStop(sourceText)) { var (m, e) = CursorHooksMerger.MergeStop(text); if (m is null) return (null, e); text = m; }
                return (text ?? "", null);
            default:
                if (path == Catalog.PathSettings && PolicyCommandOf(sourceText) is { } python)
                {
                    var (m, e) = SettingsMerger.Merge(text, python, naming);
                    if (m is null) return (null, e);
                    text = m;
                }
                if (SettingsMerger.HasSession(sourceText)) { var (m, e) = SettingsMerger.MergeSession(text, path); if (m is null) return (null, e); text = m; }
                if (SettingsMerger.HasPrompt(sourceText)) { var (m, e) = SettingsMerger.MergePrompt(text, path); if (m is null) return (null, e); text = m; }
                if (SettingsMerger.HasStop(sourceText)) { var (m, e) = SettingsMerger.MergeStop(text, path); if (m is null) return (null, e); text = m; }
                return (text ?? "", null);
        }
    }

    private static string? PolicyCommandOf(string settings)
    {
        if (SettingsMerger.Parse(settings) is not { } root || root["hooks"]?["PreToolUse"] is not JsonArray groups) return null;
        foreach (var group in groups.OfType<JsonObject>())
            foreach (var hook in (group["hooks"] as JsonArray)?.OfType<JsonObject>() ?? [])
                if (SettingsMerger.IsOurs(hook) && hook["command"] is JsonValue value && value.TryGetValue<string>(out var command)) return command;
        return null;
    }
}
