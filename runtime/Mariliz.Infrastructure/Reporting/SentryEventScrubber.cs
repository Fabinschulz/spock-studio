using Mariliz.Core.Reporting;
using Sentry;
using Sentry.Protocol;

namespace Mariliz.Infrastructure.Reporting;

// Monta um evento novo só com o que ajuda a corrigir o erro (tipo, mensagem e pilha limpos, sistema e runtime) em vez de apagar
// o que se conhece do evento do SDK: o que uma versão futura do SDK passar a coletar não sai sem alguém decidir. Fica de fora o
// que só a máquina e a pessoa sabem: usuário, nome da máquina, requisição, migalhas, dados extras, módulos, variáveis locais.
internal static class SentryEventScrubber
{
    // O sistema e o runtime ajudam a reproduzir; o resto dos contextos (dispositivo, cultura, rastro, aplicativo) não.
    private static readonly string[] KeptContexts = ["os", "runtime"];

    public static SentryEvent Clean(SentryEvent source)
    {
        var clean = new SentryEvent
        {
            Level = source.Level,
            Platform = source.Platform,
            Release = source.Release,
            Environment = source.Environment,
            // Vazio de propósito: o nome da máquina identifica a pessoa.
            ServerName = string.Empty,
            SentryExceptions = source.SentryExceptions?.Select(CleanException).ToList(),
            DebugImages = source.DebugImages?.Select(CleanImage).ToList()
        };

        if (source.Message is { } message)
            clean.Message = new SentryMessage { Message = Text(message.Message), Formatted = Text(message.Formatted) };

        foreach (var (name, value) in source.Tags) clean.SetTag(name, ReportScrubber.Text(value));
        foreach (var key in KeptContexts)
            if (source.Contexts.TryGetValue(key, out var context)) clean.Contexts[key] = context;

        return clean;
    }

    private static SentryException CleanException(SentryException source) =>
        new()
        {
            Type = source.Type,
            Value = Text(source.Value),
            Module = Location(source.Module),
            ThreadId = source.ThreadId,
            Stacktrace = source.Stacktrace is null
                ? null
                : new SentryStackTrace { Frames = source.Stacktrace.Frames.Select(CleanFrame).ToList() },
            // Só o tipo do mecanismo: o resto (Data, Meta, descrição) carrega o `Exception.Data`, que pode ter qualquer coisa.
            Mechanism = source.Mechanism is null
                ? null
                : new Mechanism { Type = source.Mechanism.Type, Handled = source.Mechanism.Handled }
        };

    private static SentryStackFrame CleanFrame(SentryStackFrame source) =>
        new()
        {
            // Só a localização: a regra de segredos apagaria nomes de arquivo compridos, e um nome de arquivo não guarda segredo.
            FileName = Location(source.FileName),
            AbsolutePath = Location(source.AbsolutePath),
            Module = Location(source.Module),
            Package = Location(source.Package),
            Function = source.Function,
            LineNumber = source.LineNumber,
            ColumnNumber = source.ColumnNumber,
            InApp = source.InApp,
            Platform = source.Platform,
            ImageAddress = source.ImageAddress,
            SymbolAddress = source.SymbolAddress,
            InstructionAddress = source.InstructionAddress,
            AddressMode = source.AddressMode,
            FunctionId = source.FunctionId
            // Sem ContextLine, PreContext, PostContext e Vars: trechos de código e valores locais ficam no computador.
        };

    // O que o serviço usa para achar os símbolos da versão; os caminhos dos arquivos são da máquina da pessoa.
    private static DebugImage CleanImage(DebugImage source) =>
        new()
        {
            Type = source.Type,
            ImageAddress = source.ImageAddress,
            ImageSize = source.ImageSize,
            DebugId = source.DebugId,
            DebugChecksum = source.DebugChecksum,
            CodeId = source.CodeId,
            DebugFile = Location(source.DebugFile),
            CodeFile = Location(source.CodeFile)
        };

    private static string? Text(string? value) => value is null ? null : ReportScrubber.Text(value);

    private static string? Location(string? value) => value is null ? null : ReportScrubber.Location(value);
}
