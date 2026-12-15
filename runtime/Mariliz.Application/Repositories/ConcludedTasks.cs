namespace Mariliz.Application.Repositories;

/// <summary>
/// Se a tarefa de uma branch já foi concluída: o pull request foi mesclado pelo Spock e isso ficou registrado no ciclo da tarefa. É o sinal que
/// deixa a limpeza automática tirar o ambiente (e depois o clone) sem esperar a idade mínima. Sem registro, a resposta é "não": o que o Spock
/// não viu acontecer (um merge feito direto no GitHub, por exemplo) segue a regra da idade.
/// </summary>
public interface IConcludedTasks
{
    bool IsConcluded(string projectId, string branch);
}
