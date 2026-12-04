import { pathTo } from '@/shared/routing';

export interface OverviewNextStep {
  title: string;
  text: string;
  action: string;
  to: string;
}

/**
 * O que a pessoa pode fazer agora com o que a leitura do projeto mostra: preparar a IA enquanto nada do Spock foi
 * aplicado, e pedir a primeira mudança depois. Com as duas coisas feitas não há o que sugerir.
 */
export function overviewNextStep(managedCapabilities: number, runs: number): OverviewNextStep | null {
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
  return null;
}
