namespace Mariliz.Application.Iac;

// IaC Runtime Abstraction: o que o Spock pede a uma ferramenta, igual para OpenTofu e Terraform. Cada operação tem
// argumentos fixos montados pelo adaptador; nada aqui aceita linha de comando livre.
public interface IIacRuntime
{
    IacEngine Engine { get; }

    string Version { get; }

    // fmt -check em toda a árvore; devolve os arquivos fora do formato (caminhos relativos ao diretório).
    Task<IacFormatResult> FormatCheckAsync(string directory, CancellationToken ct);

    // init sem backend e validate de uma pasta; não lê nem escreve state.
    Task<IacFolderValidation> ValidateAsync(string directory, string folder, string dataDirectory, CancellationToken ct);

    // init com backend, seleção do workspace, plan para um arquivo e show -json desse arquivo. Diz também onde o state
    // vive, para a aprovação saber se o plano pode ser aplicado.
    Task<IacPlanRun> PlanAsync(IacPlanSpec spec, CancellationToken ct);

    // Aplica exatamente o arquivo de plano aprovado e prova o resultado: novo plano sem mudanças, recursos no state e
    // outputs não sensíveis. Nunca roda apply sem arquivo de plano.
    Task<IacApplyRun> ApplyAsync(IacApplySpec spec, CancellationToken ct);

    // workspace list e state list: nomes de workspace e endereços de recurso, nunca atributos.
    Task<IacStateRead> StateAsync(IacStateSpec spec, CancellationToken ct);

    // force-unlock de uma trava pelo id que a própria ferramenta informou. Só com confirmação da pessoa.
    Task<string?> UnlockAsync(IacStateSpec spec, string lockId, CancellationToken ct);

    // plan -refresh-only: compara o state com a nuvem sem planejar mudança nenhuma e sem gravar o state.
    Task<IacDriftRun> DriftAsync(IacPlanSpec spec, CancellationToken ct);
}
