using System.Text.Json.Nodes;

namespace Mariliz.Application.Harness;

// C3: o .cursor/hooks.json tem formato próprio, {"version": 1, "hooks": {"sessionStart": [{"command", "timeout"}]}}, sem o grupo
// com matcher do Claude Code e do Codex. O Cursor não tem hook por prompt que injete contexto; sessão e stop são flat.
public static class CursorHooksMerger
{
    // "--ide cursor": o Cursor lê o contexto de um JSON com additional_context, não do texto puro.
    public const string SessionCommand = "spock context session --ide cursor";
    // Stop: followup_message (não decision/reason do Claude); só com status=completed.
    public const string StopCommand = "spock context stop --ide cursor";
    private const string SessionEvent = "sessionStart";
    private const string StopEvent = "stop";

    public static (string? Content, string? Error) MergeSession(string? current) => Merge(current, SessionEvent, SessionCommand, "spock context session", 15);

    public static (string? Content, string? Error) MergeStop(string? current) => Merge(current, StopEvent, StopCommand, "spock context stop", 20);

    public static string? ReleaseSession(string? current) => Release(current, SessionEvent, "spock context session");

    public static string? ReleaseStop(string? current) => Release(current, StopEvent, "spock context stop");

    public static bool HasSession(string? content) => Has(content, SessionEvent, "spock context session");

    public static bool HasStop(string? content) => Has(content, StopEvent, "spock context stop");

    private static (string? Content, string? Error) Merge(string? current, string hookEvent, string command, string oursPrefix, int timeout)
    {
        if (SettingsMerger.Parse(current) is not { } root)
            return (null, $"{Catalog.PathCursorHooks} não é um JSON válido (sem comentários nem vírgulas sobrando); a aplicação não o altera.");
        var before = root.DeepClone();
        root["version"] ??= 1;
        if (!SettingsMerger.TryGetOrCreateObject(root, "hooks", out var hooks) || !SettingsMerger.TryGetOrCreateArray(hooks!, hookEvent, out var list))
            return (null, $"{Catalog.PathCursorHooks} tem 'hooks' em formato inesperado; a aplicação não o altera.");

        var desired = new JsonObject { ["command"] = command, ["timeout"] = timeout };
        var replaced = false;
        for (var i = 0; i < list!.Count; i++)
        {
            if (list[i] is not JsonObject hook || !IsOurs(hook, oursPrefix)) continue;
            list[i] = desired.DeepClone();
            replaced = true;
        }
        if (!replaced) list.Add(desired);

        if (!string.IsNullOrWhiteSpace(current) && JsonNode.DeepEquals(before, root)) return (current, null);
        return (root.ToJsonString(SettingsMerger.Output) + "\n", null);
    }

    // Nulo quando não havia o que tirar. O "version" fica: o arquivo continua sendo um hooks.json válido para o que a equipe pôs.
    private static string? Release(string? current, string hookEvent, string oursPrefix)
    {
        if (string.IsNullOrWhiteSpace(current) || SettingsMerger.Parse(current) is not { } root) return null;
        if (root["hooks"] is not JsonObject hooks || hooks[hookEvent] is not JsonArray list) return null;

        var ours = list.OfType<JsonObject>().Where(hook => IsOurs(hook, oursPrefix)).ToList();
        if (ours.Count == 0) return null;
        foreach (var hook in ours) list.Remove(hook);
        if (list.Count == 0) hooks.Remove(hookEvent);
        return root.ToJsonString(SettingsMerger.Output) + "\n";
    }

    private static bool Has(string? content, string hookEvent, string oursPrefix) =>
        SettingsMerger.Parse(content) is { } root && root["hooks"]?[hookEvent] is JsonArray list && list.OfType<JsonObject>().Any(hook => IsOurs(hook, oursPrefix));

    private static bool IsOurs(JsonObject hook, string oursPrefix) =>
        hook["command"] is JsonValue value && value.TryGetValue<string>(out var text) &&
        text.StartsWith(oursPrefix, StringComparison.Ordinal);
}
