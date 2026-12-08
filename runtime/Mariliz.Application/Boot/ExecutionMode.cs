namespace Mariliz.Application.Boot;

// Direct: o Boot executa agora, porque é leitura ou preparação que só grava na pasta de dados do Spock.
// Handoff: o Boot prepara e abre a tela que já existe; quem pede a aprovação é ela.
// Composite: junta capacidades existentes em ordem, sem lógica própria.
public enum ExecutionMode
{
    Direct,
    Handoff,
    Composite
}
