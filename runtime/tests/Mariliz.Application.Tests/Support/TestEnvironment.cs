using System.Runtime.CompilerServices;

namespace Mariliz.Application.Tests.Support;

internal static class TestEnvironment
{
    // Roda antes de qualquer teste. A suíte sobe dezenas de processos (git, Python) ao mesmo tempo, e com a máquina carregada o Python
    // levava mais que os 20 s do produto para responder: "O runtime de IA não respondeu" sem nada estar travado.
    [ModuleInitializer]
    internal static void Initialize() => Environment.SetEnvironmentVariable("MARILIZ_AI_STARTUP_SECONDS", "180");
}
