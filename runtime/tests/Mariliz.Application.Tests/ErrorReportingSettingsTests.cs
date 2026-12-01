using Mariliz.Application.Reporting;

namespace Mariliz.Application.Tests;

public class ErrorReportingSettingsTests
{
    private const string Dsn = "https://chave@o1.ingest.example/2";

    private static ErrorReportingSettings? Read(params (string Name, string Value)[] variables) =>
        ErrorReportingSettings.FromEnvironment(name => variables.FirstOrDefault(v => v.Name == name).Value, "0.0.0");

    [Fact]
    public void Inicia_so_com_on_e_destino()
    {
        var settings = Read((ErrorReportingSettings.SwitchVariable, "on"), (ErrorReportingSettings.DsnVariable, Dsn),
            (ErrorReportingSettings.ReleaseVariable, "1.2.3"));

        Assert.Equal(new ErrorReportingSettings(Dsn, "1.2.3"), settings);
    }

    [Fact]
    public void Sem_versao_do_host_usa_a_do_motor()
    {
        var settings = Read((ErrorReportingSettings.SwitchVariable, "on"), (ErrorReportingSettings.DsnVariable, Dsn));

        Assert.Equal("0.0.0", settings!.Release);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("off")]
    [InlineData("ON")]
    [InlineData("On")]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData(" on")]
    public void Interruptor_diferente_de_on_nao_inicia(string? value)
    {
        var settings = Read((ErrorReportingSettings.SwitchVariable, value!), (ErrorReportingSettings.DsnVariable, Dsn));

        Assert.Null(settings);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sem_destino_nao_inicia_mesmo_com_on(string? dsn)
    {
        var settings = Read((ErrorReportingSettings.SwitchVariable, "on"), (ErrorReportingSettings.DsnVariable, dsn!));

        Assert.Null(settings);
    }

    [Fact]
    public void Sem_nenhuma_variavel_nao_inicia() => Assert.Null(Read());
}
