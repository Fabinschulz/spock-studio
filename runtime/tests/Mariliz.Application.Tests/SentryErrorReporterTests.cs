using Mariliz.Application.Reporting;
using Mariliz.Infrastructure.Reporting;
using Sentry;
using Sentry.Protocol;

namespace Mariliz.Application.Tests;

// Nada aqui inicia o SDK nem abre conexão: a limpeza e a configuração são conferidas sobre os objetos que o SDK entregaria.
public class SentryErrorReporterTests
{
    private static readonly ErrorReportingSettings Settings = new("https://chave@o1.ingest.example/2", "1.2.3");

    private static SentryEvent DirtyEvent()
    {
        var report = new SentryEvent
        {
            Level = SentryLevel.Error,
            ServerName = "MAQUINA-DA-ANA",
            Release = "outra",
            Environment = "outro",
            User = new SentryUser { Email = "ana@exemplo.com", Username = "ana", IpAddress = "10.0.0.7", Id = "u-1" },
            Request = new SentryRequest { Url = "http://localhost/projetos/loja-da-ana", Cookies = "sessao=1" },
            Message = new SentryMessage { Message = "falha em C:\\Users\\ana\\loja\\app.cs", Formatted = "falha para ana@exemplo.com" },
            TransactionName = "projeto.lista",
            SentryExceptions =
            [
                new SentryException
                {
                    Type = "System.IO.IOException",
                    Value = "sem acesso a C:\\Users\\ana\\loja\\pedido.json com api_key=meuvalor123",
                    Module = "Mariliz.Infrastructure",
                    Stacktrace = new SentryStackTrace
                    {
                        Frames =
                        [
                            new SentryStackFrame
                            {
                                Function = "Mariliz.Application.Plan.PlanBuilder.Build",
                                FileName = "C:\\build\\agent\\Mariliz.Application\\Plan\\PlanBuilder.cs",
                                AbsolutePath = "C:\\build\\agent\\Mariliz.Application\\Plan\\PlanBuilder.cs",
                                LineNumber = 42,
                                InApp = true,
                                ContextLine = "var segredo = \"abc\";"
                            }
                        ]
                    },
                    Mechanism = new Mechanism { Type = "UnhandledException", Handled = false, Description = "ana@exemplo.com" }
                }
            ],
            DebugImages = [new DebugImage { Type = "pe_dotnet", DebugId = "abc-1", CodeFile = "C:\\Users\\ana\\AppData\\Spock\\motor.dll" }]
        };
        report.Contexts.OperatingSystem.Name = "Windows";
        report.Contexts.Runtime.Name = ".NET";
        report.Contexts.Device.Name = "MAQUINA-DA-ANA";
        report.Contexts["cultura"] = "pt-BR";
        report.SetExtra("projeto", "Loja da Ana");
        report.SetTag("arquivo", "C:\\Users\\ana\\loja");
        report.AddBreadcrumb("abriu a loja da ana");
        report.Modules["Mariliz.Core"] = "1.0";
        report.SentryThreads = [new SentryThread { Id = 1, Name = "principal" }];
        return report;
    }

    [Fact]
    public void Remove_o_que_so_a_maquina_e_a_pessoa_sabem()
    {
        var clean = SentryEventScrubber.Clean(DirtyEvent());

        Assert.Equal(string.Empty, clean.ServerName);
        Assert.Null(clean.User.Email);
        Assert.Null(clean.User.Username);
        Assert.Null(clean.User.IpAddress);
        Assert.Null(clean.Request.Url);
        Assert.Null(clean.Request.Cookies);
        Assert.Null(clean.TransactionName);
        Assert.Empty(clean.Breadcrumbs);
        Assert.Empty(clean.Extra);
        Assert.Empty(clean.Modules);
        Assert.Empty(clean.SentryThreads ?? []);
        Assert.Null(clean.Exception);
    }

    [Fact]
    public void Mantem_so_sistema_e_runtime_dos_contextos()
    {
        var clean = SentryEventScrubber.Clean(DirtyEvent());

        Assert.Equal("Windows", clean.Contexts.OperatingSystem.Name);
        Assert.Equal(".NET", clean.Contexts.Runtime.Name);
        Assert.False(clean.Contexts.ContainsKey("device"));
        Assert.False(clean.Contexts.ContainsKey("cultura"));
    }

    [Fact]
    public void Envia_tipo_e_pilha_limpos_e_nunca_a_mensagem()
    {
        var clean = SentryEventScrubber.Clean(DirtyEvent());

        Assert.Null(clean.Message);
        Assert.Equal("[caminho]", clean.Tags["arquivo"]);

        var exception = Assert.Single(clean.SentryExceptions!);
        Assert.Equal("System.IO.IOException", exception.Type);
        Assert.Null(exception.Value);
        Assert.Equal("UnhandledException", exception.Mechanism!.Type);
        Assert.Null(exception.Mechanism.Description);

        var frame = Assert.Single(exception.Stacktrace!.Frames);
        Assert.Equal("[caminho]", frame.FileName);
        Assert.Equal("[caminho]", frame.AbsolutePath);
        Assert.Equal("Mariliz.Application.Plan.PlanBuilder.Build", frame.Function);
        Assert.Equal(42, frame.LineNumber);
        Assert.Null(frame.ContextLine);

        var image = Assert.Single(clean.DebugImages!);
        Assert.Equal("abc-1", image.DebugId);
        Assert.Equal("[caminho]", image.CodeFile);
    }

    [Fact]
    public void A_mensagem_da_excecao_nao_sai_nem_quando_parece_inofensiva()
    {
        // Um texto sem segredo, caminho nem e-mail: nenhuma regra o pegaria, e mesmo assim pode citar o nome de um projeto.
        var report = new SentryEvent
        {
            Message = new SentryMessage { Message = "Projeto loja-api não encontrado" },
            SentryExceptions = [new SentryException { Type = "System.Collections.Generic.KeyNotFoundException", Value = "A chave 'loja-api' não existe" }]
        };

        var clean = SentryEventScrubber.Clean(report);

        var exception = Assert.Single(clean.SentryExceptions!);
        Assert.Equal("System.Collections.Generic.KeyNotFoundException", exception.Type);
        Assert.Null(exception.Value);
        Assert.Null(clean.Message);
    }

    [Fact]
    public void Antes_de_enviar_o_evento_leva_componente_versao_e_ambiente()
    {
        var clean = SentryErrorReporter.BeforeSend(DirtyEvent(), Settings, "production")!;

        Assert.Equal("motor", clean.Tags["component"]);
        Assert.Equal("1.2.3", clean.Release);
        Assert.Equal("production", clean.Environment);
    }

    [Fact]
    public void Se_a_limpeza_falhar_o_evento_e_descartado()
    {
        var report = new SentryEvent { SentryExceptions = ExceptionsThatFailToEnumerate() };

        Assert.Null(SentryErrorReporter.BeforeSend(report, Settings, "production"));
    }

    private static IEnumerable<SentryException> ExceptionsThatFailToEnumerate()
    {
        yield return new SentryException();
        throw new InvalidOperationException("falha ao limpar");
    }

    [Fact]
    public void Configuracao_e_a_minima_so_de_erros()
    {
        var options = SentryErrorReporter.Options(Settings, "production");

        Assert.Equal(Settings.Dsn, options.Dsn);
        Assert.Equal("1.2.3", options.Release);
        Assert.Equal("production", options.Environment);
        Assert.False(options.SendDefaultPii);
        Assert.Equal(0, options.TracesSampleRate);
        Assert.Null(options.ProfilesSampleRate);
        Assert.Equal(0, options.MaxBreadcrumbs);
        Assert.False(options.AutoSessionTracking);
        Assert.False(options.SendClientReports);
        Assert.False(options.CaptureFailedRequests);
        Assert.False(options.EnableLogs);
        Assert.False(options.AttachStacktrace);
        Assert.True(options.DisableFileWrite);
        Assert.Equal(ReportAssembliesMode.None, options.ReportAssembliesMode);
        Assert.Equal(TimeSpan.FromSeconds(2), options.ShutdownTimeout);
        Assert.Equal(string.Empty, options.ServerName);
    }
}
