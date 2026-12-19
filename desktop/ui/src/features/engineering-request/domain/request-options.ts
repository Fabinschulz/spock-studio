/** O que cada escolha do pedido muda, escrito para quem não conhece o motor. Texto puro: a tela só escolhe o estado. */
export interface OptionCopy {
  title: string;
  /** A consequência de ligar e de desligar, sempre visíveis para a pessoa saber o que muda antes de clicar. */
  on: string;
  off: string;
}

export const IMPACT_OPTION: OptionCopy = {
  title: 'Analisar o impacto técnico',
  on: 'O resultado inclui o que a mudança afeta no código, nos contratos e nos testes.',
  off: 'Só o plano e as evidências; sem lista de impacto.'
};

export const APPROVAL_OPTION: OptionCopy = {
  title: 'Pausar antes de concluir',
  on: 'A execução para no fim e espera a sua decisão na tela de acompanhamento.',
  off: 'O Spock conclui a análise e apresenta o resultado; ações que gravam algo continuam pedindo a sua aprovação.'
};

/** A garantia vale nos dois estados de cada opção: por isso é uma constante e não uma escolha. */
export const WRITE_GUARANTEE = 'Nada é gravado no repositório sem a sua aprovação';

export interface DataLeaving {
  /** Algo sai do computador? */
  leaves: boolean;
  title: string;
  detail: string;
}

/** O que sai do computador: só o modelo marcado leva o pedido e trechos do projeto ao provedor. */
export function dataLeavingComputer(useModel: boolean): DataLeaving {
  if (!useModel) {
    return {
      leaves: false,
      title: 'Nada sai do seu computador',
      detail: 'Sem o modelo de IA, o motor planeja e analisa com as regras dele, só neste computador.'
    };
  }
  return {
    leaves: true,
    title: 'O pedido e os trechos recuperados vão ao provedor',
    detail: 'Os segredos são removidos antes do envio ao provedor do modelo configurado.'
  };
}
