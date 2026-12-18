using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O .claude/settings.json é versionado e vai para Windows, macOS e Linux: o hook de política escolhe o interpretador na hora
// e a verificação do Harness acusa quando nenhum existe. Cada caso simula a máquina com os nomes que ela tem.
public class PolicyHookInterpreterTests
{
    private static readonly string RealPython = FindRealPython() ?? throw new InvalidOperationException("Python 3 é necessário para testar o hook.");

    private static string? FindRealPython()
    {
        var runner = new SystemProcessRunner();
        foreach (var candidate in new[] { "python3", "python", "py" })
        {
            var r = runner.RunAsync(new ProcessSpec(candidate, ["--version"], Environment.CurrentDirectory, TimeSpan.FromSeconds(10)), CancellationToken.None).GetAwaiter().GetResult();
            if (!r.NotFound && r.ExitCode == 0 && (r.StandardOutput + r.StandardError).Contains("Python 3")) return candidate;
        }
        return null;
    }

    // A máquina simulada só tem os interpretadores de "available". Quem existe responde à versão e, para rodar o script de verdade, é
    // trocado pelo Python da máquina de teste; o nome pedido fica registrado para provar qual foi usado.
    private sealed class Machine(params string[] available)
    {
        public List<string> Used { get; } = [];

        public Task<ProcessResult?> Intercept(ProcessSpec spec, CancellationToken ct)
        {
            if (spec.Executable is not ("python3" or "python" or "py")) return Task.FromResult<ProcessResult?>(null);
            if (!available.Contains(spec.Executable)) return Task.FromResult<ProcessResult?>(new ProcessResult(-1, "", "", false, true));
            if (spec.Arguments is ["--version"]) return Task.FromResult<ProcessResult?>(new ProcessResult(0, "Python 3.12.4", "", false, false));

            lock (Used) Used.Add(spec.Executable);
            return RunReal(spec, ct);
        }

        private static async Task<ProcessResult?> RunReal(ProcessSpec spec, CancellationToken ct) =>
            await new SystemProcessRunner().RunAsync(spec with { Executable = RealPython }, ct);
    }

    private static string? PolicyCommand(string? settings) =>
        settings is null ? null : JsonNode.Parse(settings)!["hooks"]!["PreToolUse"]!.AsArray()
            .SelectMany(group => group!["hooks"]!.AsArray())
            .Select(hook => hook!.AsObject())
            .Where(SettingsMerger.IsOurs)
            .Select(SettingsMerger.CommandOf)
            .SingleOrDefault();

    private static async Task<(string? Command, string HookStatus, List<string> Used)> ConfigureOn(params string[] available)
    {
        var machine = new Machine(available);
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project, machine.Intercept);
        var result = await journey.ApplyAsync(await journey.PlanAsync());
        Assert.Equal("completed", result["outcome"]!.GetValue<string>());
        return (PolicyCommand(project.Read(Catalog.PathSettings)), Journey.Status(result, "EV-HOOK-001"), machine.Used);
    }

    [Fact]
    public async Task So_python_gera_o_lancador_portatil_e_a_validacao_roda_o_script_com_python()
    {
        var (command, status, used) = await ConfigureOn("python");

        Assert.Equal(SettingsMerger.PolicyHookCommand(HarnessNaming.Spock), command);
        Assert.Equal("passed", status);
        Assert.NotEmpty(used);
        Assert.All(used, executable => Assert.Equal("python", executable));
    }

    [Fact]
    public async Task So_python3_gera_o_mesmo_lancador_e_a_validacao_roda_o_script_com_python3()
    {
        var (command, status, used) = await ConfigureOn("python3");

        Assert.Equal(SettingsMerger.PolicyHookCommand(HarnessNaming.Spock), command);
        Assert.Equal("passed", status);
        Assert.NotEmpty(used);
        Assert.All(used, executable => Assert.Equal("python3", executable));
    }

    [Fact]
    public async Task So_o_lancador_py_do_Windows_tambem_serve()
    {
        var (command, status, used) = await ConfigureOn("py");

        Assert.Equal(SettingsMerger.PolicyHookCommand(HarnessNaming.Spock), command);
        Assert.Equal("passed", status);
        Assert.All(used, executable => Assert.Equal("py", executable));
    }

    [Fact]
    public async Task Sem_nenhum_interpretador_o_plano_nao_registra_o_hook_e_diz_por_que()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project, new Machine().Intercept);

        var plan = await journey.PlanAsync();

        Assert.DoesNotContain(plan.Changes, change => change.Path == HarnessNaming.Spock.HookScript);
        Assert.Contains(plan.Decisions, d => d.ComponentId == Catalog.HookPolicy && d.Decision == ComponentDecisions.Blocked);
        Assert.Contains(plan.Limitations, l => l.Code == LimitationCodes.HookBlocked && l.Message.Contains("Python 3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Hook_configurado_numa_maquina_e_validado_em_outra_sem_python_nao_passa_em_silencio()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var configure = new Journey(project, new Machine("python3").Intercept);
        Assert.Equal("completed", (await configure.ApplyAsync(await configure.PlanAsync()))["outcome"]!.GetValue<string>());

        var result = await new Journey(project, new Machine().Intercept).ValidateAsync();

        var hook = result["validation"]!["results"]!.AsArray().First(r => r!["id"]!.GetValue<string>() == "EV-HOOK-001")!;
        Assert.Equal("blocked", hook["status"]!.GetValue<string>());
        Assert.Contains("Python 3", hook["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task Comando_antigo_com_o_interpretador_de_uma_maquina_e_acusado_e_o_plano_o_troca()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project, new Machine("python3").Intercept);
        await journey.ApplyAsync(await journey.PlanAsync());
        var settings = JsonNode.Parse(project.Read(Catalog.PathSettings)!)!;
        var hook = settings["hooks"]!["PreToolUse"]![0]!["hooks"]![0]!.AsObject();
        hook["command"] = "python3";
        hook["args"] = new JsonArray("${CLAUDE_PROJECT_DIR}/" + HarnessNaming.Spock.HookScript);
        project.Write(Catalog.PathSettings, settings.ToJsonString());

        var validation = await journey.ValidateAsync();
        Assert.Equal("failed", Journey.Status(validation, "EV-HOOK-001"));

        var plan = await journey.PlanAsync();
        Assert.Contains(plan.Changes, change => change.Path == Catalog.PathSettings && change.Action is ChangeAction.Update or ChangeAction.Conflict);
    }

    // O lançador de verdade, no shell, com interpretadores falsos no PATH: é o que o Claude Code executa em cada máquina do time.
    private static async Task<ProcessResult> RunLauncher(params (string Name, bool Works)[] interpreters)
    {
        var bin = Directory.CreateTempSubdirectory("spock-launcher-").FullName;
        try
        {
            foreach (var (name, works) in interpreters)
            {
                var path = Path.Combine(bin, name);
                // O que não funciona imita o atalho da loja do Windows: existe, mas falha com qualquer argumento.
                File.WriteAllText(path, works
                    ? $"#!/bin/sh\nif [ \"$1\" = \"-c\" ]; then exit 0; fi\necho \"{name} $1\"\n/bin/cat\n"
                    : "#!/bin/sh\nexit 9\n");
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            var env = new Dictionary<string, string> { ["PATH"] = bin, ["CLAUDE_PROJECT_DIR"] = "/projeto com espaco" };
            return await new SystemProcessRunner().RunAsync(
                new ProcessSpec("/bin/sh", ["-c", SettingsMerger.PolicyHookCommand(HarnessNaming.Spock)], bin, TimeSpan.FromSeconds(20), "carga-do-hook", Environment: env), CancellationToken.None);
        }
        finally { Directory.Delete(bin, true); }
    }

    [UnixFact]
    public async Task Lancador_usa_python_quando_so_ele_existe_e_repassa_a_entrada()
    {
        var result = await RunLauncher(("python", true));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("python /projeto com espaco/.claude/hooks/spock-policy.py", result.StandardOutput);
        Assert.Contains("carga-do-hook", result.StandardOutput);
    }

    [UnixFact]
    public async Task Lancador_usa_python3_quando_so_ele_existe()
    {
        var result = await RunLauncher(("python3", true));

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("python3 ", result.StandardOutput);
    }

    [UnixFact]
    public async Task Lancador_pula_o_python3_que_so_finge_existir_e_usa_o_python()
    {
        var result = await RunLauncher(("python3", false), ("python", true));

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("python ", result.StandardOutput);
    }

    [UnixFact]
    public async Task Lancador_sem_interpretador_bloqueia_a_acao_e_explica()
    {
        var result = await RunLauncher(("python3", false));

        Assert.Equal(2, result.ExitCode);
        Assert.Contains(SettingsMerger.NoPythonMessage, result.StandardError);
    }
}
