using System.Runtime.CompilerServices;

namespace Mariliz.Runtime.IntegrationTests;

internal static class TestEnvironment
{
    // Roda antes de qualquer teste e os motores que a suíte sobe herdam. Várias classes sobem motor e Python ao mesmo tempo, e com o executor
    // carregado a partida fria do Python passa dos 20 s do produto sem nada estar travado (a mesma razão do ajuste da suíte da aplicação).
    // Um Python que não sobe continua falhando: só o prazo da partida cresce.
    [ModuleInitializer]
    internal static void Initialize() => Environment.SetEnvironmentVariable("MARILIZ_AI_STARTUP_SECONDS", "180");
}
