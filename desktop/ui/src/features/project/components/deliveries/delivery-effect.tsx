import { MetricGrid, MetricItem, ResourceView } from '@/shared/components';
import type { Resource } from '@/shared/hooks';
import type { ContextDeliveryEffect } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';

import { readEffect, type GroupOutcome } from '../../domain/delivery-effect';
import styles from './delivery-effect.module.scss';

const percent = (rate: number) => `${Math.round(rate * 100)}%`;

function outcomeValue(outcome: GroupOutcome, showRate: boolean): string {
  if (outcome.closed === 0) return 'Sem dado';
  return showRate && outcome.rate !== null
    ? percent(outcome.rate)
    : `${outcome.withoutFailure} de ${plural(outcome.closed, 'terminada', 'terminadas')}`;
}

/**
 * Como terminaram as execuções que receberam contexto e as do mesmo tipo que não receberam. O motor só relaciona o que o registro de entregas e o
 * diário de execuções dizem; quem recebe contexto pode ser quem tem a tarefa mais bem descrita, então a tela nunca afirma que o contexto causou o resultado.
 */
export function DeliveryEffect({ effect }: { effect: Resource<ContextDeliveryEffect> }) {
  return (
    <ResourceView
      resource={effect}
      loading="Lendo o efeito no resultado…"
      fallbackError="Não foi possível ler como terminaram as execuções que receberam contexto."
    >
      {(value) => <EffectBody effect={value} />}
    </ResourceView>
  );
}

function EffectBody({ effect }: { effect: ContextDeliveryEffect }) {
  const reading = readEffect(effect);
  if (reading.kind === 'empty') {
    return (
      <p className={styles.note}>
        Efeito no resultado: nenhuma execução do Spock recebeu contexto neste registro ainda, então não há o que
        comparar.
      </p>
    );
  }
  const showRate = reading.kind === 'comparable';
  return (
    <section className={styles.effect} aria-label="Efeito do contexto no resultado das execuções">
      <MetricGrid aria-label="Resultado das execuções, com e sem contexto entregue" density="compact">
        <MetricItem
          label="Com contexto entregue"
          value={outcomeValue(reading.with, showRate)}
          hint={`${plural(effect.withContext.runs, 'execução', 'execuções')}, ${plural(reading.with.closed, 'terminada', 'terminadas')}: ${reading.with.withoutFailure} sem falha`}
        />
        <MetricItem
          label="Sem contexto entregue"
          value={outcomeValue(reading.without, showRate)}
          hint={`${plural(effect.withoutContext.runs, 'execução', 'execuções')}, ${plural(reading.without.closed, 'terminada', 'terminadas')}: ${reading.without.withoutFailure} sem falha`}
        />
      </MetricGrid>
      <p className={styles.note}>
        {showRate
          ? 'Proporção das execuções terminadas sem falha (concluídas, com ou sem ressalvas). '
          : `Poucas execuções para comparar: a proporção só aparece com pelo menos ${reading.minimum} terminadas em cada grupo. `}
        Compara execuções do tipo {effect.kinds.join(', ')}
        {effect.since ? ` iniciadas desde ${formatEngineDate(effect.since)}, quando o registro de entregas começa` : ''}
        . É uma relação observada, não prova que o contexto causou o resultado.
      </p>
    </section>
  );
}
