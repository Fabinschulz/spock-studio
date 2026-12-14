import { Disclosure, MetricGrid, MetricItem } from '@/shared/components';

import { reviewTotalLabel } from '../domain/review-summary';
import { reviewGlanceSummary, type ReviewGlanceCounts } from '../domain/review-readings';
import styles from '../review-center-page.module.scss';

/** Numeros reais do hub Para revisar: por origem e urgentes, sem inventar saude. */
export function ReviewGlance({
  counts,
  total,
  hasProject
}: {
  counts: ReviewGlanceCounts;
  total: number;
  hasProject: boolean;
}) {
  return (
    <div className={styles.glance}>
      <p className={styles.glanceStatus} role="status">
        {reviewGlanceSummary(counts, hasProject)}
      </p>
      <MetricGrid aria-label={`Resumo do que espera você: ${reviewTotalLabel(total)}`} density="compact">
        <MetricItem
          label="Execuções"
          value={counts.executions === null ? 'Sem dado' : counts.executions}
          tone={counts.executions && counts.executions > 0 ? 'warning' : 'neutral'}
        />
        {hasProject ? (
          <MetricItem
            label="Modernização"
            value={counts.modernization === null ? 'Sem dado' : counts.modernization}
            tone={counts.modernization && counts.modernization > 0 ? 'warning' : 'neutral'}
          />
        ) : null}
        {hasProject ? (
          <MetricItem
            label="Infraestrutura"
            value={counts.infrastructure === null ? 'Sem dado' : counts.infrastructure}
            tone={counts.infrastructure && counts.infrastructure > 0 ? 'warning' : 'neutral'}
          />
        ) : null}
        <MetricItem label="Pendências" value={total} tone={total > 0 ? 'warning' : 'neutral'} />
        <MetricItem label="Urgentes" value={counts.urgent} tone={counts.urgent > 0 ? 'danger' : 'neutral'} />
      </MetricGrid>
      <Disclosure summary="Como ler este resumo" className={styles.method}>
        <dl className={styles.readings}>
          <div>
            <dt>Execuções</dt>
            <dd>
              Pedidos em awaiting_approval ou requires_intervention em todos os projetos. O numero da barra de status
              conta so isso.
            </dd>
          </div>
          {hasProject ? (
            <div>
              <dt>Modernização / Infraestrutura</dt>
              <dd>
                Itens do projeto aberto. Zero e lista vazia apos leitura; &quot;Sem dado&quot; e falha de leitura, nao
                sucesso.
              </dd>
            </div>
          ) : null}
          <div>
            <dt>Pendências / Urgentes</dt>
            <dd>
              Pendencias soma o que as origens prontas devolveram. Urgentes sao as que pedem intervencao (nao so
              aprovacao). Em dia so quando tudo leu e a soma e zero.
            </dd>
          </div>
        </dl>
      </Disclosure>
    </div>
  );
}
