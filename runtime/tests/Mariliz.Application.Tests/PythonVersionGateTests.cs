using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public sealed class PythonVersionGateTests
{
    private static PythonVersionGate.Runner Fake(Dictionary<string, string?> answers, List<string>? asked = null) => (program, arguments, _) =>
    {
        asked?.Add($"{program} {string.Join(' ', arguments)}");
        return Task.FromResult(answers.TryGetValue(program, out var answer) ? answer : null);
    };

    [Fact]
    public async Task Fica_com_o_314_e_deixa_o_312_de_fora()
    {
        var answers = new Dictionary<string, string?> { ["old"] = "3 12", ["new"] = "3 14" };

        var choice = await PythonVersionGate.ChooseAsync(["old", "new"], Fake(answers), CancellationToken.None);

        Assert.Equal(["new"], choice.Usable);
        Assert.Equal(["old"], choice.Rejected.Select(item => item.Path));
    }

    [Fact]
    public async Task Versao_mais_nova_que_a_minima_serve()
    {
        var choice = await PythonVersionGate.ChooseAsync(["next"], Fake(new() { ["next"] = "3 15" }), CancellationToken.None);

        Assert.Equal(["next"], choice.Usable);
    }

    [Fact]
    public async Task Sem_nenhum_que_sirva_a_mensagem_diz_o_que_foi_achado_e_como_resolver()
    {
        var choice = await PythonVersionGate.ChooseAsync(["a", "b"], Fake(new() { ["a"] = "3 12", ["b"] = "3 12" }), CancellationToken.None);

        Assert.Empty(choice.Usable);
        var message = choice.Explain();
        Assert.Contains("Python 3.14", message);
        Assert.Contains("só achou o Python 3.12", message);
        Assert.Contains("MARILIZ_PYTHON", message);
    }

    [Fact]
    public async Task Interpretador_que_nao_responde_nao_serve_e_a_mensagem_nao_inventa_versao()
    {
        var choice = await PythonVersionGate.ChooseAsync(["broken"], Fake(new()), CancellationToken.None);

        Assert.Empty(choice.Usable);
        Assert.Contains("não achou um Python que execute", choice.Explain());
    }

    [Fact]
    public async Task Resposta_fora_do_formato_conta_como_sem_versao()
    {
        var choice = await PythonVersionGate.ChooseAsync(["odd"], Fake(new() { ["odd"] = "Python 3.14.7" }), CancellationToken.None);

        Assert.Empty(choice.Usable);
    }

    [Fact]
    public async Task No_Windows_o_py_lista_os_outros_pythons_e_o_314_entra()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "O launcher py só existe no Windows.");
        var launcherList = "Installed Pythons found by py Launcher for Windows\n" +
                           " -V:3.12 *        C:\\Python312\\python.exe\n" +
                           " -V:Astral/CPython3.14.7 C:\\uv\\cpython-3.14.7\\python.exe\n";
        var answers = new Dictionary<string, string?>
        {
            [@"C:\tools\py.exe"] = "3 12", // sem argumentos de listagem o py abre o padrão da máquina
            [@"C:\Python312\python.exe"] = "3 12",
            [@"C:\uv\cpython-3.14.7\python.exe"] = "3 14"
        };
        var asked = new List<string>();
        var run = new PythonVersionGate.Runner((program, arguments, _) =>
        {
            asked.Add($"{program} {string.Join(' ', arguments)}");
            if (program == @"C:\tools\py.exe" && arguments is ["-0p"]) return Task.FromResult<string?>(launcherList);
            return Task.FromResult(answers.GetValueOrDefault(program));
        });

        var choice = await PythonVersionGate.ChooseAsync([@"C:\tools\py.exe"], run, CancellationToken.None);

        Assert.Equal([@"C:\uv\cpython-3.14.7\python.exe"], choice.Usable);
        Assert.Contains(@"C:\tools\py.exe -0p", asked);
    }

    [Fact]
    public async Task Com_um_que_serve_o_launcher_nem_e_consultado()
    {
        var asked = new List<string>();

        await PythonVersionGate.ChooseAsync([@"C:\tools\py.exe", "python"], Fake(new() { [@"C:\tools\py.exe"] = "3 12", ["python"] = "3 14" }, asked), CancellationToken.None);

        Assert.DoesNotContain(asked, call => call.EndsWith("-0p", StringComparison.Ordinal));
    }

    [Fact]
    public void Le_o_caminho_de_cada_linha_da_lista_do_launcher()
    {
        const string output = "Installed Pythons found by py Launcher for Windows\r\n" +
                              " -V:3.13          C:\\Program Files\\Python313\\python.exe\r\n" +
                              " -V:3.12 *        C:\\Users\\ana\\AppData\\Local\\Programs\\Python\\Python312\\python.exe\r\n" +
                              " -V:Astral/CPython3.14.7 C:\\Users\\ana\\AppData\\Roaming\\uv\\python\\cpython-3.14.7-windows-x86_64-none\\python.exe\r\n" +
                              " -3.11-64         C:\\Python311\\python.exe\r\n";

        var paths = PythonVersionGate.ParseLauncherList(output);

        Assert.Equal(
        [
            @"C:\Program Files\Python313\python.exe",
            @"C:\Users\ana\AppData\Local\Programs\Python\Python312\python.exe",
            @"C:\Users\ana\AppData\Roaming\uv\python\cpython-3.14.7-windows-x86_64-none\python.exe",
            @"C:\Python311\python.exe"
        ], paths);
    }

    [Fact]
    public async Task Python_de_verdade_responde_a_versao()
    {
        var python = PythonRuntimeLayout.Candidates(AppContext.BaseDirectory, null, null, Environment.GetEnvironmentVariable("PATH")).FirstOrDefault();
        Assert.SkipWhen(python is null, "Sem Python no PATH.");

        var choice = await PythonVersionGate.ChooseAsync([python!], CancellationToken.None);

        // O que importa aqui é conseguir ler uma versão, seja qual for: nenhum interpretador achado fica sem versão.
        Assert.DoesNotContain(choice.Rejected, item => item.Version is null);
    }
}
