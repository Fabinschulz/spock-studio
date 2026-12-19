import { omissionHeadline } from '@/features/context';
import { MetricGrid, MetricItem } from '@/shared/components';
import type { ContextDelivery } from '@/shared/schema';

import { summarizeDeliveries } from '../../domain/delivery-summary';
import { count } from '../../domain/knowledge-text';
import { BudgetBar } from './budget-bar';

/**
 * O que o Spock disponibilizou, em quatro números, calculados das entregas lidas (todas, sem os filtros da lista): o motor
 * devolve as últimas, então o resumo diz de quantas se trata em vez de parecer o histórico inteiro.
 */
export function DeliverySummaryBar({ deliveries }: { deliveries: readonly ContextDelivery[] }) {
  const summary = summarizeDeliveries(deliveries);
  const median = summary.budgetMedian;
  const percent = median === null ? null : Math.round(median * 100);

  return (
    <MetricGrid aria-label="Resumo das entregas lidas" density="compact">
      <MetricItem label="Entregas" value={summary.total} hint="Últimas entregas lidas, até 20" />
      <MetricItem
        label="Para quem"
        value={count(summary.tools.length, 'ferramenta', 'ferramentas')}
        hint={summary.tools.map((tool) => `${tool.label} ${tool.count}`).join(' · ')}
      />
      <MetricItem
        label="Orçamento usado"
        value={percent === null ? 'Sem dados' : `${percent}%`}
        hint={
          percent === null ? (
            'Nenhuma entrega com orçamento'
          ) : (
            <span>
              Mediana do orçamento de tokens{' '}
              <BudgetBar ratio={median} label="Mediana do orçamento usado" text={`${percent}%`} />
            </span>
          )
        }
      />
      <MetricItem
        label="Ficou de fora"
        value={summary.omittedItems}
        tone={summary.omittedItems > 0 ? 'warning' : 'neutral'}
        hint={
          summary.topOmission
            ? `Mais frequente: ${omissionHeadline(summary.topOmission.code).toLowerCase()} (${summary.topOmission.count})`
            : summary.omittedItems > 0
              ? 'Sem o motivo item a item'
              : 'Nenhum item de fora'
        }
      />
    </MetricGrid>
  );
}
