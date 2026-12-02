using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;

namespace Mariliz.Application.Tests.Support;

/// <summary>
/// Só para medição: leva a chamada de modelo ao Claude Code CLI, com o login da própria pessoa (uma assinatura ou uma organização),
/// em vez de uma chave de API. O CLI é um agente, não a API de mensagens: roda numa pasta vazia, com as ferramentas desligadas, recebe
/// o prompt pela entrada padrão e devolve JSON com o resultado e o uso. Não há limite de tokens de saída nem modo JSON; o que o
/// modelo devolve passa pelas mesmas conferências da revisão. Cada chamada carrega o contexto do próprio Claude Code (dezenas de mil
/// tokens), então o uso contado aqui é o consumo real da franquia, e não o do diff.
/// </summary>
internal sealed class ClaudeCliChatTransport(string executable, string cliModel, TimeSpan? timeout = null) : IModelChatTransport
{
    // O que o CLI não pode usar: nada de editar, rodar comando, ler fora do prompt nem acessar a rede.
    private const string DisallowedTools = "Edit,Write,NotebookEdit,Bash,Read,Grep,Glob,WebFetch,WebSearch,Task,TodoWrite";

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromMinutes(4);

    public static string? Find()
    {
        if (Environment.GetEnvironmentVariable("MARILIZ_CLAUDE_CLI") is { Length: > 0 } explicitPath && File.Exists(explicitPath)) return explicitPath;
        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : new[] { "" };
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                foreach (var extension in extensions)
                {
                    var candidate = Path.Combine(directory.Trim().Trim('"'), "claude" + extension);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch (ArgumentException) { /* entrada inválida no PATH: segue para a próxima */ }
        }
        return null;
    }

    public async Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
    {
        var prompt = Compose(request);
        var workFolder = Directory.CreateTempSubdirectory("spock-medicao-cli-").FullName;
        try
        {
            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = workFolder,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var argument in new[] { "-p", "--model", cliModel, "--output-format", "json", "--permission-mode", "plan", "--disallowedTools", DisallowedTools })
                start.ArgumentList.Add(argument);

            Process process;
            try { process = Process.Start(start) ?? throw new InvalidOperationException(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                throw new EngineException("MODEL_UNAVAILABLE", "O Claude Code CLI não pôde ser iniciado.");
            }

            using (process)
            {
                var output = process.StandardOutput.ReadToEndAsync(ct);
                var error = process.StandardError.ReadToEndAsync(ct);
                await process.StandardInput.WriteAsync(prompt.AsMemory(), ct);
                process.StandardInput.Close();

                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(_timeout);
                try
                {
                    await process.WaitForExitAsync(limit.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    throw new EngineException("MODEL_TIMEOUT", "O Claude Code CLI não respondeu no prazo.");
                }

                return Read(await output, await error, process.ExitCode);
            }
        }
        finally
        {
            try { Directory.Delete(workFolder, recursive: true); } catch (IOException) { }
        }
    }

    private static string Compose(ChatRequest request)
    {
        var text = new StringBuilder();
        foreach (var message in request.Messages.Where(message => message.Role == "system")) text.AppendLine(message.Content).AppendLine();
        text.AppendLine("---").AppendLine();
        foreach (var message in request.Messages.Where(message => message.Role != "system")) text.AppendLine(message.Content);
        if (request.JsonObject) text.AppendLine().AppendLine("Responda somente com o objeto JSON pedido, sem texto antes nem depois e sem cercas de código.");
        return text.ToString();
    }

    private static ChatTransportResult Read(string output, string error, int exitCode)
    {
        JsonObject? result = null;
        try
        {
            var node = JsonNode.Parse(output.Trim());
            result = node switch
            {
                JsonObject single => single,
                JsonArray many => many.OfType<JsonObject>().LastOrDefault(item => item["type"]?.GetValue<string>() == "result"),
                _ => null
            };
        }
        catch (System.Text.Json.JsonException) { }

        var combined = (output + "\n" + error).ToLowerInvariant();
        if (combined.Contains("not logged in", StringComparison.Ordinal) || combined.Contains("please run /login", StringComparison.Ordinal) || combined.Contains("invalid api key", StringComparison.Ordinal))
            throw new EngineException("MODEL_AUTH_FAILED", "O Claude Code CLI não está com login: rode o script que faz o login e tente de novo.");
        if (result is null || result["is_error"]?.GetValue<bool>() == true || exitCode != 0)
            throw new EngineException(combined.Contains("overloaded", StringComparison.Ordinal) || combined.Contains("rate limit", StringComparison.Ordinal) ? "MODEL_OVERLOADED" : "MODEL_UNAVAILABLE",
                "O Claude Code CLI não devolveu uma resposta válida.");

        var text = result["result"]?.GetValue<string>() ?? throw new EngineException("MODEL_INVALID_RESPONSE", "A resposta do CLI veio sem texto.");
        Dump(text);
        var usage = result["usage"] as JsonObject;
        // Conta tudo o que o CLI informa: é o consumo real da franquia, não só o diff.
        var input = Count(usage, "input_tokens") + Count(usage, "cache_read_input_tokens") + Count(usage, "cache_creation_input_tokens");
        var version = (result["modelUsage"] as JsonObject)?.Select(pair => pair.Key).FirstOrDefault() ?? "claude-code-cli";
        return new ChatTransportResult(StripFence(text), version, input, Count(usage, "output_tokens"));
    }

    // Para investigar resposta fora do contrato: com MARILIZ_EVAL_DUMP, cada resposta do modelo vai para um arquivo da pasta indicada.
    private static int _dumped;

    private static void Dump(string text)
    {
        if (Environment.GetEnvironmentVariable("MARILIZ_EVAL_DUMP") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"resposta-{Interlocked.Increment(ref _dumped):D3}.txt"), text);
    }

    private static int Count(JsonObject? usage, string name) => usage?[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;

    // O JSON às vezes vem dentro de uma cerca de código, mesmo quando se pede sem.
    private static string StripFence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal)) return trimmed;
        var firstLine = trimmed.IndexOf('\n');
        var last = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        return firstLine > 0 && last > firstLine ? trimmed[(firstLine + 1)..last].Trim() : trimmed;
    }
}
