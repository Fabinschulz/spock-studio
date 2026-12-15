namespace Mariliz.Application.Boot;

public enum PermissionVerdict
{
    // O Boot pode executar agora.
    Allowed,
    // O Boot só prepara e abre a tela; a aprovação e a execução são dela.
    HandoffOnly,
    Denied
}
