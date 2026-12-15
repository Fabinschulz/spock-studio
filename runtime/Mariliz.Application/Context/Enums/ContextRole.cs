namespace Mariliz.Application.Context;

/// <summary>
/// Quem vai usar o pacote no ciclo da tarefa. Não é permissão (isso é do <see cref="ContextConsumer"/>): decide quais seções do pacote
/// fazem sentido para o trabalho de cada um. O padrão, <see cref="Implementer"/>, é o pacote inteiro de sempre.
/// </summary>
public enum ContextRole
{
    /// <summary>Quem edita o código: recebe tudo o que a intenção traz.</summary>
    Implementer = 0,

    /// <summary>Quem planeja: o ticket, a evidência, o mapa e o que a equipe já decidiu; sem o histórico de commits, os comandos e o estado do harness.</summary>
    Planner = 1,

    /// <summary>
    /// Quem revisa: os critérios, o mapa de quem usa, as decisões e os comandos que conferem; sem a evidência por busca (o ponto de partida do
    /// implementador, que enviesaria a leitura do diff), sem o histórico de commits e sem o conhecimento de outros projetos.
    /// </summary>
    Reviewer = 2
}
