import { Disclosure, MetricGrid, MetricItem } from '@/shared/components';
import { plural } from '@/shared/utils';

import { summarizeActivity } from '../../domain/activity-summary';
import { formatWindow } from '../../domain/format';
import { readingOf } from '../../domain/management-areas';
import type { ManagementData } from '../../hooks/use-management-reading';
import styles from '../../management.module.scss';

/** Numeros reais da Visao geral num olhar: atencao, riscos, atividades e fontes, sem inventar saude. */
export function OverviewGlance({ value }: { value: ManagementData }) {
  const reading = readingOf(value);
  const activity = summarizeActivity(value.integrations);
  const attentionCount = reading.attention.hasData ? reading.attention.items.length : null;
  const risksCount = value.risks.hasData ? value.risks.risks.length : null;
  const periodHint = formatWindow(value.metrics.periodFrom, value.metrics.periodTo);

  return (
    <div className={styles.glance}>
      <MetricGrid aria-label="Resumo do andamento" density="compact">
        <MetricItem
          label="Pontos de atenção"
          value={attentionCount === null ? 'Sem dado' : attentionCount}
          tone={attentionCount && attentionCount > 0 ? 'warning' : 'neutral'}
        />
        <MetricItem
          label="Riscos ativos"
          value={risksCount === null ? 'Sem dado' : risksCount}
          tone={risksCount && risksCount > 0 ? 'warning' : 'neutral'}
        />
        <MetricItem label="Atividades sincronizadas" value={activity.total} />
        <MetricItem
          label="Fontes vinculadas"
          value={value.integrations.length}
          hint={
            value.integrations.length === 0
              ? 'Nenhuma ferramenta vinculada'
              : plural(value.integrations.length, 'fonte', 'fontes')
          }
        />
        <MetricItem label="Recorte" value={`${value.metrics.periodWeeks} sem.`} hint={periodHint} />
      </MetricGrid>
      <Disclosure summary="O que entra neste resumo" className={styles.method}>
        <p className={styles.muted}>
          Atenção vem de regras fixas do motor (riscos, prazo vencido, sincronização incompleta ou leitura atrasada).
          Riscos ativos são os que a última leitura ainda aponta. Atividades e fontes vêm das integrações vinculadas.
          Ausência de dado não vira zero: aparece como "Sem dado".
        </p>
      </Disclosure>
    </div>
  );
}
