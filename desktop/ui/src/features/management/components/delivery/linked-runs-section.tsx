import {
  Disclosure,
  EmptyState,
  MetricGrid,
  MetricItem,
  PageSection,
  ResourceView,
  StatusChip,
  type Tone
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { LinkedItem } from '@/shared/schema';
import { formatEngineDate, plural, runKindLabel, runStateLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import styles from '../../management.module.scss';
import type { ManagementApi } from '../../service/management-api';

const PROVIDER_LABEL: Record<string, string> = { github: 'GitHub', jira: 'Jira' };
const CATEGORY_TONE: Record<string, Tone> = { done: 'success', inProgress: 'info', todo: 'neutral' };

/** As ligações são feitas no detalhe de cada execução; aqui só se lê. */
export function LinkedRunsSection({ management, projectId }: { management: ManagementApi; projectId: string }) {
  const load = useCallback(() => management.linkedRuns(projectId), [management, projectId]);
  const linked = useAsyncResource(load);

  return (
    <PageSection
      title="Execuções ligadas a itens"
      description="Só leitura: a ligação nasce no detalhe de uma execução."
    >
      <ResourceView
        resource={linked}
        loading="Lendo as execuções ligadas…"
        fallbackError="Não foi possível ler as execuções ligadas."
      >
        {({ items }) =>
          items.length === 0 ? (
            <EmptyState
              action={
                <Button type="button" variant="outlined" size="small" href={pathTo('runs')}>
                  Abrir Execuções
                </Button>
              }
            >
              Nenhuma execução foi ligada a um item deste projeto ainda. Ligue pelo detalhe de uma execução.
            </EmptyState>
          ) : (
            <LinkedGlance items={items} />
          )
        }
      </ResourceView>
    </PageSection>
  );
}

function LinkedGlance({ items }: { items: readonly LinkedItem[] }) {
  const runs = items.reduce((sum, item) => sum + item.runs.length, 0);
  const outside = items.filter((item) => !item.available).length;

  return (
    <>
      <MetricGrid aria-label="Resumo das execuções ligadas" density="compact">
        <MetricItem label="Itens com vínculo" value={items.length} />
        <MetricItem label="Execuções ligadas" value={runs} />
        {outside > 0 ? (
          <MetricItem
            label="Itens fora do recorte"
            value={outside}
            tone="warning"
            hint={plural(outside, 'item fora do recorte atual', 'itens fora do recorte atual')}
          />
        ) : null}
      </MetricGrid>
      <Disclosure summary="Ver cada item e execução">
        <ul className={styles.rows} aria-label="Itens com execuções ligadas">
          {items.map((item) => (
            <ItemRow key={`${item.integrationId}:${item.kind}:${item.externalId}`} item={item} />
          ))}
        </ul>
        <p className={styles.muted}>
          Para abrir uma execução, use o detalhe em{' '}
          <Button type="button" variant="text" size="small" href={pathTo('runs')}>
            Execuções
          </Button>
          .
        </p>
      </Disclosure>
    </>
  );
}

function ItemRow({ item }: { item: LinkedItem }) {
  return (
    <li className={styles.item}>
      <div className={styles.itemHead}>
        <span>
          <span className={styles.rowTitle}>#{item.externalId}</span>
          {item.available ? (
            <span> {item.title}</span>
          ) : (
            <span className={styles.muted}> fora do recorte atual da integração</span>
          )}
          <span className={styles.muted}>
            {' '}
            · {item.provider ? (PROVIDER_LABEL[item.provider] ?? item.provider) : 'Integração removida'}
          </span>
        </span>
        {item.available && item.status ? (
          <StatusChip tone={CATEGORY_TONE[item.statusCategory ?? ''] ?? 'neutral'}>{item.status}</StatusChip>
        ) : null}
      </div>
      <ul className={styles.plainList} aria-label={`Execuções ligadas ao item ${item.externalId}`}>
        {item.runs.map((run) => (
          <li key={run.runId} className={styles.muted}>
            {runKindLabel(run.kind)} · {runStateLabel(run.state)} · {formatEngineDate(run.startedAt)}
          </li>
        ))}
      </ul>
    </li>
  );
}
