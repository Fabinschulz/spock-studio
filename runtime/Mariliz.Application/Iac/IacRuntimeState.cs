namespace Mariliz.Application.Iac;

public enum IacRuntimeState
{
    // Há uma instalação verificada e compatível pronta para uso.
    Ready,
    // Há uma instalação feita fora do Spock, compatível, esperando a pessoa decidir se o Spock pode usá-la.
    ExternalAvailable,
    // Nada instalado; o Spock pode oferecer a instalação.
    Missing,
    // A pessoa disse "Não instalar agora": nada é oferecido até ela pedir.
    Declined,
    // Há instalações, mas nenhuma atende ao mínimo do Spock e às exigências do projeto.
    Incompatible,
    // O sistema ou a arquitetura desta máquina não tem pacote oficial.
    UnsupportedPlatform
}
