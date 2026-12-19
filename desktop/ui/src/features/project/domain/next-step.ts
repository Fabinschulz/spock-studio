import { pathTo } from '@/shared/routing';

export interface OverviewNextStep {
  title: string;
  text: string;
  /** Sem `action` e `to`, o passo só informa: não há o que fazer agora. */
  action?: string;
  to?: string;
}

/**
 * O que a pessoa pode fazer agora com o que a leitura do projeto mostra: preparar a IA enquanto nada do Spock foi
 * aplicado, e pedir a primeira mudança depois. Com as duas coisas feitas o resumo diz que nada está pendente, em vez de
 * sumir: quem abre a tela sempre lê a resposta.
 */
export function overviewNextStep(managedCapabilities: number, runs: number): OverviewNextStep {
  if (managedCapabilities === 0)
    return {
      title: 'Prepare o projeto para a IA',
      text: 'Ainda não há regras nem assistentes do Spock Studio aplicados aqui.',
      action: 'Preparar o projeto',
      to: pathTo('configure')
    };
  if (runs === 0)
    return {
      title: 'Faça o primeiro pedido',
      text: 'O projeto está preparado. Descreva uma mudança e veja o impacto antes de qualquer alteração.',
      action: 'Fazer um pedido',
      to: pathTo('engineeringRequest')
    };
  return {
    title: 'Nada pendente',
    text: 'O projeto está preparado e já tem execuções. Os pontos de atenção, se houver, estão logo abaixo.'
  };
}
