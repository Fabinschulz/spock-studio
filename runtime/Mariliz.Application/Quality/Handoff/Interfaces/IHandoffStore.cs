namespace Mariliz.Application.Quality.Handoff;

/// <summary>Onde o último handoff de cada branch de tarefa fica: um registro por (projeto, branch), que sobrevive ao fechamento do app.</summary>
public interface IHandoffStore
{
    /// <summary>O registro gravado, ou nulo se não existe ou está ilegível, de outra versão ou de outro lugar (vai para quarentena, sem derrubar nada).</summary>
    QaHandoff? Find(string projectId, string branch);

    /// <summary>Grava (arquivo temporário e troca) no lugar do registro da branch.</summary>
    void Save(string projectId, string branch, QaHandoff handoff);
}
