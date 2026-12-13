using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;
using static Mariliz.Application.JsonRead;

namespace Mariliz.Runtime;

// C2: o que os hooks da IDE chamam. "spock context session" no começo da sessão e "spock context prompt" a cada prompt. A saída
// padrão vira contexto da sessão, então só sai por ali o que é para a IDE. Nunca falha a sessão nem o prompt: o código é sempre 0.
// INT-05: "spock context stop" no fim de cada turno do Claude Code. Só diz algo (um JSON de reabertura) quando há alteração sem revisão
// atual; no resto, nenhuma saída. O código de saída 2 reabriria o agente com o stderr, então aqui qualquer problema sai em 0 e sem texto.
internal static class ContextHookEntry
{
    public const string Command = "context";
    public const string AuditAction = AuditActions.IdeBootstrap;
    public const string PromptAuditAction = AuditActions.IdePrompt;
    public const string StopAuditAction = AuditActions.IdeStop;

    public const string Usage = """
        Uso: spock context session [--project-dir <pasta>] [--budget <tokens>] [--ide cursor]
             spock context prompt [--project-dir <pasta>]
             spock context stop [--project-dir <pasta>] [--ide cursor]

        session escreve na saída padrão o contexto de abertura do projeto da pasta (padrão: CLAUDE_PROJECT_DIR, o cwd que a IDE
        manda na entrada ou a pasta atual). Se o Harness gravou só as instruções (sem servidor MCP), antepõe o aviso INT-03.
        prompt escreve um aviso curto só quando o contexto mudou desde o começo da sessão, uma fonte ficou velha ou o assunto pede
        uma ferramenta do Spock; no resto, nada. Os dois só leem o que o Spock Studio gravou.
        Com --ide cursor, a sessão sai no JSON que o Cursor lê ({"additional_context": ...}).
        stop roda no fim do turno: sem alteração na pasta de trabalho, nada; com alteração sem revisão atual, escreve uma vez por
        pendência. No Claude Code: {"decision":"block","reason":...}. No Cursor (--ide cursor): {"followup_message":...} só quando
        status=completed; aborted/error ou loop_count>0 ficam em silêncio. Só lê o git e o que o Spock gravou; falha termina quieto.
        """;

    public static int Run(string[] args)
    {
        if (args is not [("session" or "prompt" or "stop") and var mode, .. var options]) return UsageError("Use 'context session', 'context prompt' ou 'context stop'.");
        string? directory = null;
        int? budget = null;
        var cursor = false;
        for (var index = 0; index < options.Length; index++)
        {
            var value = index + 1 < options.Length ? options[index + 1] : null;
            switch (options[index])
            {
                case "--project-dir" when !string.IsNullOrWhiteSpace(value):
                    directory = value;
                    break;
                case "--budget" when mode == "session" && int.TryParse(value, out var tokens):
                    budget = tokens;
                    break;
                case "--ide" when (mode is "session" or "stop") && value == "cursor":
                    cursor = true;
                    break;
                default:
                    // Saída 2 num hook de fim de turno reabre o agente com este texto: aqui um erro de uso só falha em silêncio para a IDE.
                    return UsageError($"Argumento desconhecido ou sem valor: {options[index]}.", mode == "stop" ? 1 : 2);
            }
            index++;
        }

        var input = HookInput.Read();
        directory ??= Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR") ?? input.Cwd ?? Environment.CurrentDirectory;
        if (mode == "stop") return Stop(directory, input, cursor);
        string text;
        try
        {
            text = mode == "session" ? Session(directory, budget, input, cursor ? IdeIds.Cursor : null) : Prompt(directory, input);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Na abertura a mensagem vai para a IDE no lugar do contexto; no prompt, um erro não pode virar texto a cada pergunta.
            if (mode != "session")
            {
                Console.Error.WriteLine($"Spock: o aviso do prompt não pôde ser montado ({ex.GetType().Name}).");
                return 0;
            }
            text = $"Spock: o contexto do projeto não pôde ser montado agora ({ex.GetType().Name}). Chame spock_context_bootstrap pelo MCP.\n";
        }
        Console.Out.Write(cursor ? new JsonObject { ["additional_context"] = text }.ToJsonString() + "\n" : text);
        return 0;
    }

    // O hook roda a cada resposta do agente: o prazo próprio faz o motor desistir antes da IDE e o teto de uma falha é o silêncio.
    private static readonly TimeSpan StopDeadline = TimeSpan.FromSeconds(15);

    private static int Stop(string directory, HookInput input, bool cursor)
    {
        try
        {
            using var deadline = new CancellationTokenSource(StopDeadline);
            var reply = Task.Run(() => EndOfTurn(directory, input, cursor, deadline.Token), deadline.Token).GetAwaiter().GetResult();
            if (reply is not null) Console.Out.Write(reply + "\n");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Fim de turno nunca trava o agente: sem projeto, sem git, sem permissão, estourou o prazo, é tudo silêncio.
        }
        return 0;
    }

    private static async Task<string?> EndOfTurn(string directory, HookInput input, bool cursor, CancellationToken ct)
    {
        // Cursor: só reabre com status=completed; aborted/error ou loop já continuado ficam quietos.
        if (cursor && (!string.Equals(input.Status, "completed", StringComparison.Ordinal) || input.LoopCount > 0))
            return null;

        var scope = Scope.Of(directory);
        if (scope.Project is not { } project || !scope.Workspace.TryGetRoot(project.ProjectId, out var root)) return null;

        var git = new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory());
        var guard = new EndOfTurnGuard(git.HasWorkingTreeChangesAsync, git.ReadWorkingTreeAsync, new FileReviewStore(scope.DataRoot), new FileEndOfTurnStore(scope.DataRoot));
        var continued = cursor ? input.LoopCount > 0 : input.StopHookActive;
        var result = await guard.EvaluateAsync(project.ProjectId, root, continued, ct);
        if (result.Reason is not { } reason) return null;

        // Só códigos e o id da cópia: nunca a pasta, o texto do lembrete nem trecho de código.
        var detail = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["signals"] = new JsonArray([.. result.Signals.Select(signal => (JsonNode)signal)])
        };
        if (cursor) detail["ide"] = IdeIds.Cursor;
        scope.Audit.Record(StopAuditAction, detail);
        return cursor
            ? new JsonObject { ["followup_message"] = reason }.ToJsonString(StopJson)
            : new JsonObject { ["decision"] = "block", ["reason"] = reason }.ToJsonString(StopJson);
    }

    // Acento e aspas sem escape: o texto vai para o agente, e o Claude Code lê o JSON em UTF-8.
    private static readonly JsonSerializerOptions StopJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // "ide" no evento marca quem chamou o hook: só o Cursor tem comando próprio; o Claude Code e o Codex chamam o mesmo, sem marca.
    private static string Session(string directory, int? budget, HookInput input, string? ide)
    {
        var scope = Scope.Of(directory);
        if (scope.Project is not { } project)
        {
            RecordDenied(scope, "session", ide);
            return "Spock: esta pasta não está aberta no Spock Studio. Abra-a no aplicativo para a IDE receber o contexto do projeto.\n";
        }

        // INT-03: se o Harness gravou só as instruções (sem servidor MCP), o aviso vai na abertura — a tela Agentes já mostra no-connection.
        var tip = scope.ConnectionTip(project.ProjectId, ide);

        // Mesmo ContextEngine do MCP (fontes via EngineComposition). O refresh do índice fica no processo longo (MCP/Boot).
        var package = scope.Compose(project, new TiktokenTokenizers(), budget, new ContextDestination(ContextChannels.SessionHook, ide));
        var selection = ContextSelection.Of(package);
        var detail = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["contextVersion"] = package.ContextVersion,
            ["items"] = package.Items.Count,
            ["usedTokens"] = package.UsedTokens,
            ["selectionUsed"] = selection.Count(entry => entry.State == ContextSelectionStates.Used),
            ["selectionSkipped"] = selection.Count(entry => entry.State == ContextSelectionStates.Skipped)
        };
        if (ide is not null) detail["ide"] = ide;
        if (tip is not null) detail["tip"] = IdeConnectionTips.TipCode;
        scope.Audit.Record(AuditAction, detail);
        // É a referência do hook por prompt: o que mudar depois disso vira aviso.
        if (input.SessionId is { } session) new FileIdeSessionStore(scope.DataRoot).Write(project.ProjectId, session, PromptSignalRules.Opened(package));
        return tip is null ? package.Text : tip + package.Text;
    }

    // Sem o id da sessão não há como saber o que já foi dito, e o aviso se repetiria a cada prompt: fica em silêncio. Pasta fora do
    // Spock também, porque o hook de sessão já avisou.
    private static string Prompt(string directory, HookInput input)
    {
        if (input.SessionId is not { } session) return "";
        var scope = Scope.Of(directory);
        if (scope.Project is not { } project)
        {
            RecordDenied(scope, "prompt", null);
            return "";
        }

        // Todos os itens entram (orçamento máximo): o aviso olha a versão e o frescor, não o texto do pacote. Nada é entregue à IDE, então
        // não é entrega para o registro.
        var package = scope.Compose(project, new CharacterTokenizers(), ContextEngine.MaxBudget, ContextDestination.None);
        var store = new FileIdeSessionStore(scope.DataRoot);
        var result = PromptSignalRules.Evaluate(package, input.Prompt, store.Read(project.ProjectId, session));
        store.Write(project.ProjectId, session, result.State);
        if (result.Lines.Count > 0)
            scope.Audit.Record(PromptAuditAction, new JsonObject
            {
                ["projectId"] = project.ProjectId,
                ["contextVersion"] = package.ContextVersion,
                ["signals"] = new JsonArray([.. result.Signals.Select(signal => (JsonNode)signal)])
            });
        return result.Text;
    }

    // A pasta não é de projeto aberto no Spock. Sem projeto não há projectId: o evento diz só o código e qual hook foi recusado,
    // nunca a pasta. Falha ao gravar não pode derrubar a sessão nem o prompt.
    private static void RecordDenied(Scope scope, string hook, string? ide)
    {
        var detail = new JsonObject { ["code"] = McpErrorCodes.ProjectNotFound, ["hook"] = hook };
        if (ide is not null) detail["ide"] = ide;
        try
        {
            scope.Audit.Record(AuditActions.IdeDenied, detail);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Spock: a recusa não pôde ser registrada ({ex.GetType().Name}).");
        }
    }

    private sealed record Scope(string DataRoot, SystemClock Clock, WorkspaceAuthorizer Workspace, AuthorizedProject? Project, FileAuditLog Audit)
    {
        public static Scope Of(string directory)
        {
            var dataRoot = FileRunStore.DefaultDataRoot();
            var clock = new SystemClock();
            var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(dataRoot));
            // A pasta da IDE escolhe a cópia, como no MCP com --project-dir; nunca autoriza pasta nova.
            var project = McpProjectResolver.ForDirectory(workspace, directory, McpEntry.DeclarationIn);
            return new Scope(dataRoot, clock, workspace, project, new FileAuditLog(dataRoot, clock));
        }

        // Falha no diagnóstico não pode derrubar a sessão: sem tip, o contexto segue.
        // A versão do contexto não entra no critério no-connection: passa nulo de propósito (sem montar o pacote duas vezes).
        public string? ConnectionTip(string projectId, string? ide)
        {
            try
            {
                var harness = new HarnessStatusService(Workspace, new LocalProjectFilesFactory(), Clock);
                return new IdeDiagnosticsService(Workspace, Audit, Clock, harness.Inspect, _ => null)
                    .FirstSessionTip(projectId, ide);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return null;
            }
        }

        public ContextPackage Compose(AuthorizedProject project, ITokenizers tokenizers, int? budget, ContextDestination destination)
        {
            using var transport = new HttpsConnectorTransport();
            // Paridade com MCP: mesmas fontes do motor. Bootstrap não monta development/…; a composição fica pronta
            // se o orçamento/intent do hook evoluir, sem subir Python neste processo curto.
            using var composition = new EngineComposition(DataRoot, Clock, Audit, new SystemProcessRunner(), BuildEdition.IacPolicy());
            return ContextComposition.Engine(Workspace, DataRoot, Clock, Audit, transport, tokenizers, composition)
                .Compose(project.ProjectId, ContextIntents.Bootstrap, budget, destination: destination);
        }
    }

    // Carregar a tabela do tiktoken triplicava o tempo do hook (medido em 2026-11-18), e o prompt não usa a contagem.
    private sealed class CharacterTokenizers : ITokenizers
    {
        public TokenCounter For(string? provider, string? model) => new(text => text.Length / 3, false, "caracteres/3");
    }

    // O JSON que a IDE manda na entrada do hook (Claude Code e Codex usam os mesmos nomes; o Cursor manda workspace_roots no lugar
    // de cwd). Rodado à mão, sem entrada, fica vazio.
    private sealed record HookInput(string? SessionId, string? Prompt, string? Cwd, bool StopHookActive = false, string? Status = null, int LoopCount = 0)
    {
        private const int MaxSessionId = 200;
        private const int MaxPrompt = 20_000;
        private static readonly HookInput Empty = new(null, null, null);

        public static HookInput Read()
        {
            if (!Console.IsInputRedirected) return Empty;
            var reading = Task.Run(Console.In.ReadToEnd);
            if (!reading.Wait(TimeSpan.FromSeconds(2))) return Empty;
            try
            {
                // O pipe do PowerShell 5.1 manda um BOM antes do JSON (o mesmo caso do MCP, ADR-0009).
                if (JsonNode.Parse(reading.Result.TrimStart('﻿')) is not JsonObject root) return Empty;
                var session = Text(root, "session_id");
                var prompt = Text(root, "prompt");
                var status = Text(root, "status");
                var loop = root["loop_count"] is JsonValue loopValue && loopValue.TryGetValue<int>(out var count) ? count : 0;
                return new HookInput(
                    session is { Length: > 0 and <= MaxSessionId } ? session : null,
                    prompt is { Length: > MaxPrompt } ? prompt[..MaxPrompt] : prompt,
                    Text(root, "cwd") is { Length: > 0 } cwd ? cwd
                        : root["workspace_roots"] is JsonArray roots && roots.FirstOrDefault() is JsonValue first && first.TryGetValue<string>(out var folder) && folder.Length > 0 ? folder
                        : null,
                    root["stop_hook_active"] is JsonValue active && active.TryGetValue<bool>(out var continued) && continued,
                    status is { Length: > 0 } ? status : null,
                    loop);
            }
            catch (JsonException)
            {
                return Empty;
            }
        }
    }

    private static int UsageError(string message, int code = 2)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine(Usage);
        return code;
    }
}
