namespace Mariliz.Application.Iac;

// Onde o Spock guarda as operações de cada projeto: cópia da configuração, arquivo de plano, histórico.
public interface IIacWorkArea
{
    string OperationDirectory(string projectId, string operationId);

    // Copia a configuração da raiz de IaC (sem .terraform/, planos e, a menos que pedido, state local) para dentro da
    // operação. O projeto nunca é tocado.
    IacSnapshot Snapshot(string projectRoot, string iacRoot, string destination, bool includeLocalState);

    // Apaga a cópia do state local feita para o plano; o state do projeto fica onde estava.
    void DiscardLocalState(string snapshotDirectory);

    void DeleteOperation(string projectId, string operationId);

    // Apaga o .terraform da operação (providers e módulos baixados); a cópia da configuração e o plano ficam.
    void DiscardData(string dataDirectory);

    string HashFile(string path);

    // O hash da configuração como Snapshot calcularia (caminho e conteúdo, sem state, .terraform, planos e logs), sem
    // copiar nada: compara o projeto de agora e a cópia guardada com o hash do plano.
    string ConfigHash(string directory);

    // Hash do arquivo de state, ou null quando ele não existe.
    string? StateHash(string path);

    void CopyState(string from, string to);

    // Devolve ao projeto o state que o apply gravou na cópia, guardando o anterior como .backup, como a ferramenta faz. Se o
    // state do projeto mudou desde o plano (expectedHash), nada é sobrescrito: o novo fica em recoveryDirectory e o erro
    // IAC_STATE_CONFLICT diz onde.
    void ReturnState(string from, string to, string? expectedHash, string recoveryDirectory);

    IReadOnlyList<IacOperation> History(string projectId);

    void Save(IacOperation operation);
}
