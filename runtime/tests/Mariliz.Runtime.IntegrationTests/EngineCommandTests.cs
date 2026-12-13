using System.Diagnostics;
using System.Text;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Runtime.IntegrationTests;

// C2: o que o lançador spock repassa ao motor. Os hooks da IDE chamam "context session" e "context prompt"; um argumento que o motor não
// entende não pode virar um sidecar parado esperando o protocolo.
public sealed class EngineCommandTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("spock-dados-").FullName;
    private readonly string _project = Directory.CreateTempSubdirectory("spock-projeto-").FullName;
    private readonly string _task = Directory.CreateTempSubdirectory("spock-tarefa-").FullName;

    private const string Declaration = "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n";

    public void Dispose()
    {
        foreach (var folder in new[] { _data, _project, _task }) DeleteTree(folder);
    }

    // Os objetos do git são somente leitura, e no Windows isso impede apagar a pasta.
    private static void DeleteTree(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(folder, recursive: true);
    }

    private Task<(int Code, string Out, string Err)> Run(params string[] arguments) => RunWith(null, arguments);

    // input é o JSON que a IDE manda na entrada do hook.
    private async Task<(int Code, string Out, string Err)> RunWith(string? input, params string[] arguments)
    {
        var dll = Path.Combine(AppContext.BaseDirectory, "Mariliz.Runtime.dll");
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, UseShellExecute = false,
            // Os testes não leem nem gravam os dados de verdade da pessoa.
            Environment = { ["MARILIZ_DATA_DIR"] = _data },
            WorkingDirectory = Path.GetTempPath()
        };
        // Quem roda o teste dentro do Claude Code herdaria a pasta dele, que tem precedência sobre o cwd da entrada.
        psi.Environment.Remove("CLAUDE_PROJECT_DIR");
        psi.ArgumentList.Add(dll);
        foreach (var argument in arguments) psi.ArgumentList.Add(argument);
        using var engine = Process.Start(psi)!;
        if (input is not null) await engine.StandardInput.WriteAsync(input);
        engine.StandardInput.Close();
        var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;
        var stdout = engine.StandardOutput.ReadToEndAsync(timeout);
        var stderr = engine.StandardError.ReadToEndAsync(timeout);
        await engine.WaitForExitAsync(timeout);
        return (engine.ExitCode, await stdout, await stderr);
    }

    [Fact]
    public async Task Version_responde_e_argumento_desconhecido_nao_vira_sidecar()
    {
        var version = await Run("version");
        var unknown = await Run("ajuda");

        Assert.Equal(0, version.Code);
        Assert.Matches(@"^\d+\.\d+\.\d+", version.Out.Trim());
        Assert.Equal(2, unknown.Code);
        Assert.Equal(string.Empty, unknown.Out);
        Assert.Contains("spock mcp --project-dir", unknown.Err);
    }

    // INT-02: o Spock cria a pasta da tarefa (um worktree) fora da pasta do projeto aberto. Ela é do mesmo projeto, e o spock.yaml
    // versionado diz qual; o MCP já resolvia assim, e o hook tem de resolver igual.
    [Fact]
    public async Task Hook_de_sessao_numa_pasta_de_tarefa_fora_do_projeto_resolve_pelo_id_estavel()
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"), Declaration);
        File.WriteAllText(Path.Combine(_task, "spock.yaml"), Declaration);
        Directory.CreateDirectory(Path.Combine(_task, "src"));
        var projectId = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project).Project!.ProjectId;

        var (code, stdout, _) = await Run("context", "session", "--project-dir", Path.Combine(_task, "src"));

        Assert.Equal(0, code);
        Assert.StartsWith("# Contexto do projeto", stdout);
        Assert.Contains(projectId, File.ReadAllText(Path.Combine(_data, "audit.ndjson")));
    }

    [Fact]
    public async Task Hook_numa_pasta_de_outro_projeto_ou_sem_id_continua_recusando()
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"), Declaration);
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project);

        File.WriteAllText(Path.Combine(_task, "spock.yaml"), Declaration.Replace("spk-01M7GTEK00ABCDEFGHJKMNPQRS", "spk-01M7GTEK00ZZZZZZZZZZZZZZZZ"));
        var other = await Run("context", "session", "--project-dir", _task);
        File.WriteAllText(Path.Combine(_task, "spock.yaml"), "schema: 1\nproject:\n  name: sem-id\n");
        var withoutId = await Run("context", "session", "--project-dir", _task);

        Assert.Contains("não está aberta no Spock Studio", other.Out);
        Assert.Contains("não está aberta no Spock Studio", withoutId.Out);
    }

    [Fact]
    public async Task Hook_com_duas_copias_abertas_do_mesmo_projeto_nao_escolhe_por_conta_propria()
    {
        var second = Directory.CreateTempSubdirectory("spock-copia-").FullName;
        try
        {
            foreach (var folder in new[] { _project, second }) File.WriteAllText(Path.Combine(folder, "spock.yaml"), Declaration);
            File.WriteAllText(Path.Combine(_task, "spock.yaml"), Declaration);
            var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data));
            workspace.Authorize(_project);
            workspace.Authorize(second);

            var (_, stdout, _) = await Run("context", "session", "--project-dir", _task);

            Assert.Contains("não está aberta no Spock Studio", stdout);
        }
        finally
        {
            Directory.Delete(second, recursive: true);
        }
    }

    [Fact]
    public async Task Hook_de_sessao_entrega_o_contexto_da_pasta_e_registra_na_trilha()
    {
        Directory.CreateDirectory(Path.Combine(_project, "src"));
        File.WriteAllText(Path.Combine(_project, "spock.yaml"),
            "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        var projectId = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project).Project!.ProjectId;

        var (code, stdout, _) = await Run("context", "session", "--project-dir", Path.Combine(_project, "src"));

        Assert.Equal(0, code);
        Assert.StartsWith("# Contexto do projeto", stdout);
        Assert.Contains("spk-01M7GTEK00ABCDEFGHJKMNPQRS", stdout);
        var trail = string.Join("\n", Directory.EnumerateFiles(_data, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains("ide.bootstrap", trail);
        Assert.Contains(projectId, trail);
        Assert.Contains("ctx-", trail);
    }

    [Fact]
    public async Task Hook_por_prompt_sugere_uma_vez_por_sessao_e_nao_grava_o_prompt()
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"),
            "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project);
        var cwd = System.Text.Json.JsonSerializer.Serialize(_project);
        const string secret = "Como está o drift do Terraform da conta zebra-azul?";
        var prompt = $$"""{"session_id":"s-1","hook_event_name":"UserPromptSubmit","cwd":{{cwd}},"prompt":"{{secret}}"}""";

        var opened = await RunWith($$"""{"session_id":"s-1","hook_event_name":"SessionStart","cwd":{{cwd}}}""", "context", "session");
        var first = await RunWith(prompt, "context", "prompt");
        var again = await RunWith(prompt, "context", "prompt");
        var noSession = await RunWith($$"""{"cwd":{{cwd}},"prompt":"{{secret}}"}""", "context", "prompt");

        Assert.Equal(0, opened.Code);
        Assert.StartsWith("# Contexto do projeto", opened.Out);
        Assert.Equal(0, first.Code);
        Assert.StartsWith("Spock:\n- Para infraestrutura", first.Out.ReplaceLineEndings("\n"));
        Assert.Equal((0, ""), (again.Code, again.Out));
        Assert.Equal((0, ""), (noSession.Code, noSession.Out));
        var trail = string.Join("\n", Directory.EnumerateFiles(_data, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains("ide.prompt", trail);
        Assert.Contains("hint:infrastructure", trail);
        Assert.DoesNotContain("zebra-azul", trail);
    }

    // C3: o Cursor lê o contexto de um JSON (additional_context) e manda a pasta em workspace_roots, não em cwd.
    [Fact]
    public async Task Hook_de_sessao_do_cursor_responde_em_json_pela_pasta_do_workspace()
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"),
            "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: cursor\n");
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project);
        var roots = System.Text.Json.JsonSerializer.Serialize(new[] { _project });
        var input = $$"""{"session_id":"c-1","hook_event_name":"sessionStart","workspace_roots":{{roots}},"is_background_agent":false}""";

        var inside = await RunWith(input, "context", "session", "--ide", "cursor");
        var outside = await RunWith("""{"session_id":"c-2"}""", "context", "session", "--ide", "cursor", "--project-dir", Path.GetTempPath());
        var other = await RunWith(input, "context", "session", "--ide", "vscode");

        Assert.Equal(0, inside.Code);
        var context = System.Text.Json.Nodes.JsonNode.Parse(inside.Out)!["additional_context"]!.GetValue<string>();
        Assert.StartsWith("# Contexto do projeto", context);
        Assert.Contains("spk-01M7GTEK00ABCDEFGHJKMNPQRS", context);
        Assert.Contains("não está aberta no Spock Studio", System.Text.Json.Nodes.JsonNode.Parse(outside.Out)!["additional_context"]!.GetValue<string>());
        Assert.Equal(2, other.Code);
    }

    [Fact]
    public async Task Hook_por_prompt_fora_de_projeto_fica_em_silencio()
    {
        var input = $$"""{"session_id":"s-1","prompt":"terraform"}""";

        var outside = await RunWith(input, "context", "prompt", "--project-dir", _project);
        var budget = await RunWith(input, "context", "prompt", "--budget", "500");

        Assert.Equal((0, ""), (outside.Code, outside.Out));
        Assert.Equal(2, budget.Code);
    }

    [Fact]
    public async Task Hook_de_sessao_fora_de_projeto_avisa_sem_falhar_a_sessao()
    {
        var outside = await Run("context", "session", "--project-dir", _project);
        var wrong = await Run("context", "outra-coisa");

        Assert.Equal(0, outside.Code);
        Assert.Contains("não está aberta no Spock Studio", outside.Out);
        Assert.Equal(2, wrong.Code);
        Assert.Equal(string.Empty, wrong.Out);
    }

    // C4: o diagnóstico de IDE distingue o Cursor pela marca no evento; sem marca, o hook é do Claude Code (ou do Codex).
    [Fact]
    public async Task Hook_de_sessao_marca_o_Cursor_no_evento_e_o_Claude_Code_fica_sem_marca()
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"),
            "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: cursor\n");
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project);

        await Run("context", "session", "--project-dir", _project);
        await RunWith("""{"session_id":"c-1"}""", "context", "session", "--ide", "cursor", "--project-dir", _project);

        var events = AuditEvents("ide.bootstrap");
        Assert.Equal(2, events.Count);
        Assert.Null(events[0]["detail"]!["ide"]);
        Assert.Equal("cursor", events[1]["detail"]!["ide"]!.GetValue<string>());
    }

    // INT-03: Harness com só as instruções (sem servidor MCP) → SessionStart / additional_context antepõe o aviso no-connection.
    [Fact]
    public async Task Hook_de_sessao_avisa_no_connection_quando_so_as_instrucoes_foram_gravadas()
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"), Declaration);
        File.WriteAllText(Path.Combine(_project, "spock.lock"), """
            schema: 1
            engine: 0.1.0
            aiEnvironment: claude-code
            specification:
              version: ""
              contentHash: ""
            components:
              - id: mariliz.ide.claude-bootstrap
                kind: rule
                version: 0.1.1
            managedFiles: []
            """);
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project);

        var plain = await Run("context", "session", "--project-dir", _project);
        var cursor = await RunWith("""{"session_id":"c-1"}""", "context", "session", "--ide", "cursor", "--project-dir", _project);

        Assert.Equal(0, plain.Code);
        Assert.StartsWith("Spock:", plain.Out);
        Assert.Contains("servidor MCP não foi gravado", plain.Out);
        Assert.Contains("tela Agentes", plain.Out);
        Assert.Contains("# Contexto do projeto", plain.Out);
        Assert.DoesNotContain("RealSession", plain.Out, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(0, cursor.Code);
        var context = System.Text.Json.Nodes.JsonNode.Parse(cursor.Out)!["additional_context"]!.GetValue<string>();
        // Cursor sem regra/MCP no lock não acusa no-connection do Cursor; o tip é da IDE marcada.
        Assert.StartsWith("# Contexto do projeto", context);

        File.WriteAllText(Path.Combine(_project, "spock.lock"), """
            schema: 1
            engine: 0.1.0
            aiEnvironment: cursor
            specification:
              version: ""
              contentHash: ""
            components:
              - id: mariliz.ide.cursor-rule
                kind: rule
                version: 0.1.0
            managedFiles: []
            """);
        var cursorOnly = await RunWith("""{"session_id":"c-2"}""", "context", "session", "--ide", "cursor", "--project-dir", _project);
        var tipped = System.Text.Json.Nodes.JsonNode.Parse(cursorOnly.Out)!["additional_context"]!.GetValue<string>();
        Assert.StartsWith("Spock:", tipped);
        Assert.Contains("Cursor", tipped);
        Assert.Contains("ferramentas MCP", tipped);
        Assert.Contains("tip", AuditEvents("ide.bootstrap").Last()["detail"]!.ToJsonString());
        Assert.Contains("no-connection", AuditEvents("ide.bootstrap").Last()["detail"]!.ToJsonString());
    }

    [Fact]
    public async Task Hook_fora_de_projeto_registra_a_recusa_sem_projeto_e_sem_a_pasta()
    {
        var cwd = System.Text.Json.JsonSerializer.Serialize(_project);

        await Run("context", "session", "--project-dir", _project);
        await RunWith("""{"session_id":"c-2"}""", "context", "session", "--ide", "cursor", "--project-dir", _project);
        await RunWith($$"""{"session_id":"s-9","cwd":{{cwd}},"prompt":"drift do terraform"}""", "context", "prompt");

        var denied = AuditEvents("ide.denied");
        Assert.Equal(3, denied.Count);
        Assert.All(denied, entry =>
        {
            var detail = entry["detail"]!.AsObject();
            Assert.Equal("PROJECT_NOT_FOUND", detail["code"]!.GetValue<string>());
            Assert.Null(detail["projectId"]);
            Assert.DoesNotContain(Path.GetFileName(_project), detail.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain("terraform", detail.ToJsonString(), StringComparison.Ordinal);
        });
        Assert.Equal(["session", "session", "prompt"], denied.Select(entry => entry["detail"]!["hook"]!.GetValue<string>()));
        Assert.Equal([null, "cursor", null], denied.Select(entry => entry["detail"]!["ide"]?.GetValue<string>()));
    }

    // INT-05: o hook de fim de turno do Claude Code. Cada teste roda o executável de verdade, num repositório git descartável.

    private static void Git(string folder, params string[] arguments)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-c", "user.email=teste@exemplo.test", "-c", "user.name=Teste", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false" }.Concat(arguments))
            psi.ArgumentList.Add(argument);
        using var process = Process.Start(psi)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private string OpenRepository(string aiEnvironment = "claude-code")
    {
        File.WriteAllText(Path.Combine(_project, "spock.yaml"), Declaration.Replace("claude-code", aiEnvironment));
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { }\n");
        Git(_project, "init", "-q");
        Git(_project, "add", ".");
        Git(_project, "commit", "-q", "-m", "inicio");
        return new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project).Project!.ProjectId;
    }

    private static string StopInput(string cwd, bool active = false) =>
        $$"""{"session_id":"s-1","hook_event_name":"Stop","cwd":{{System.Text.Json.JsonSerializer.Serialize(cwd)}},"stop_hook_active":{{(active ? "true" : "false")}},"last_assistant_message":"pronto"}""";

    // Cursor: status + loop_count (não stop_hook_active); saída followup_message.
    private static string CursorStopInput(string cwd, string status = "completed", int loopCount = 0) =>
        $$"""{"session_id":"c-1","status":{{System.Text.Json.JsonSerializer.Serialize(status)}},"loop_count":{{loopCount}},"cwd":{{System.Text.Json.JsonSerializer.Serialize(cwd)}}}""";

    [Fact]
    public async Task Hook_de_fim_de_turno_sem_alteracao_nao_diz_nada_e_nao_grava_nada()
    {
        OpenRepository();

        var (code, stdout, stderr) = await RunWith(StopInput(_project), "context", "stop");

        Assert.Equal((0, "", ""), (code, stdout, stderr));
        Assert.Empty(AuditEvents("ide.stop"));
        Assert.False(Directory.Exists(Path.Combine(_data, "ide-stop")));
    }

    [Fact]
    public async Task Hook_de_fim_de_turno_no_cursor_com_alteracao_emite_followup_message()
    {
        var projectId = OpenRepository();
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { int Total() => 1; }\n");

        var first = await RunWith(CursorStopInput(_project), "context", "stop", "--ide", "cursor");
        var second = await RunWith(CursorStopInput(_project), "context", "stop", "--ide", "cursor");

        Assert.Equal(0, first.Code);
        var reply = System.Text.Json.Nodes.JsonNode.Parse(first.Out)!.AsObject();
        Assert.Null(reply["decision"]);
        Assert.Contains("spock_review_changes", reply["followup_message"]!.GetValue<string>());
        Assert.Equal((0, ""), (second.Code, second.Out));
        var detail = AuditEvents("ide.stop").Single()["detail"]!.AsObject();
        Assert.Equal(projectId, detail["projectId"]!.GetValue<string>());
        Assert.Equal("cursor", detail["ide"]!.GetValue<string>());
    }

    [Fact]
    public async Task Hook_de_fim_de_turno_no_cursor_sem_completed_ou_com_loop_fica_quieto()
    {
        OpenRepository();
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { int Total() => 1; }\n");

        var aborted = await RunWith(CursorStopInput(_project, status: "aborted"), "context", "stop", "--ide", "cursor");
        var looped = await RunWith(CursorStopInput(_project, loopCount: 1), "context", "stop", "--ide", "cursor");

        Assert.Equal((0, ""), (aborted.Code, aborted.Out));
        Assert.Equal((0, ""), (looped.Code, looped.Out));
        Assert.Empty(AuditEvents("ide.stop"));
    }

    [Fact]
    public async Task Hook_de_fim_de_turno_com_alteracao_sem_revisao_reabre_o_agente_uma_vez()
    {
        var projectId = OpenRepository();
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { int Total() => 1; }\n");

        var first = await RunWith(StopInput(_project), "context", "stop");
        var second = await RunWith(StopInput(_project), "context", "stop");

        Assert.Equal(0, first.Code);
        var reply = System.Text.Json.Nodes.JsonNode.Parse(first.Out)!.AsObject();
        Assert.Equal("block", reply["decision"]!.GetValue<string>());
        var reason = reply["reason"]!.GetValue<string>();
        Assert.Contains("spock_review_changes", reason);
        Assert.DoesNotContain(_project, reason);
        Assert.DoesNotContain("class Pay", reason);
        Assert.Equal((0, ""), (second.Code, second.Out));
        var detail = AuditEvents("ide.stop").Single()["detail"]!.AsObject();
        Assert.Equal(projectId, detail["projectId"]!.GetValue<string>());
        Assert.Equal("review-missing", detail["signals"]![0]!.GetValue<string>());
        Assert.DoesNotContain(_project, detail.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_project, File.ReadAllText(Directory.EnumerateFiles(Path.Combine(_data, "ide-stop")).Single()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hook_de_fim_de_turno_com_stop_hook_active_nao_reabre_de_novo()
    {
        OpenRepository();
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { int Total() => 1; }\n");

        var continued = await RunWith(StopInput(_project, active: true), "context", "stop");
        var normal = await RunWith(StopInput(_project), "context", "stop");

        Assert.Equal((0, ""), (continued.Code, continued.Out));
        Assert.StartsWith("{\"decision\":\"block\"", normal.Out);
    }

    [Fact]
    public async Task Hook_de_fim_de_turno_numa_pasta_de_tarefa_resolve_pelo_id_estavel()
    {
        OpenRepository();
        File.WriteAllText(Path.Combine(_task, "spock.yaml"), Declaration);
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { int Total() => 1; }\n");

        var (code, stdout, _) = await RunWith(StopInput(_task), "context", "stop");

        Assert.Equal(0, code);
        Assert.StartsWith("{\"decision\":\"block\"", stdout);
    }

    [Fact]
    public async Task Hook_de_fim_de_turno_sem_projeto_sem_git_ou_com_argumento_errado_nunca_trava_o_agente()
    {
        var outside = await RunWith(StopInput(_task), "context", "stop");

        File.WriteAllText(Path.Combine(_project, "spock.yaml"), Declaration);
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project);
        File.WriteAllText(Path.Combine(_project, "Pay.cs"), "class Pay { }\n");
        var noGit = await RunWith(StopInput(_project), "context", "stop");
        var noInput = await RunWith(null, "context", "stop", "--project-dir", _project);
        var garbage = await RunWith("isto não é json", "context", "stop", "--project-dir", _project);
        var wrong = await RunWith(StopInput(_project), "context", "stop", "--budget", "500");

        Assert.Equal((0, ""), (outside.Code, outside.Out));
        Assert.Equal((0, ""), (noGit.Code, noGit.Out));
        Assert.Equal((0, ""), (noInput.Code, noInput.Out));
        Assert.Equal((0, ""), (garbage.Code, garbage.Out));
        // Saída 2 reabriria o agente com este texto: um uso errado do comando falha em 1, sem nada na saída padrão.
        Assert.Equal((1, ""), (wrong.Code, wrong.Out));
    }

    private List<System.Text.Json.Nodes.JsonObject> AuditEvents(string action) =>
        !File.Exists(Path.Combine(_data, "audit.ndjson")) ? [] :
        File.ReadAllLines(Path.Combine(_data, "audit.ndjson"))
            .Select(line => System.Text.Json.Nodes.JsonNode.Parse(line)!.AsObject())
            .Where(entry => entry["action"]!.GetValue<string>() == action)
            .ToList();
}
