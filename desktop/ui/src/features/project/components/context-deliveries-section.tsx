import { ContextSelectionSummary, summarizeOmissionCodes } from '@/features/context';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, PageSection, ResourceView, StatusChip, type Tone } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { ContextDelivery } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import styles from '../project-page.module.scss';
import { readContextDeliveries } from '../service/knowledge-registry-api';

const CHANNELS: Record<string, string> = {
  'ide.mcp': 'Ferramenta MCP',
  'ide.resource': 'Resource MCP',
  'ide.hook': 'Hook de sessão',
  cli: 'CLI',
  internal: 'Fluxo interno',
  unspecified: 'Canal não informado'
};

const CLASSIFICATIONS: Record<string, { label: string; tone: Tone }> = {
  declared: { label: 'Declarado', tone: 'info' },
  approved: { label: 'Aprovado por você', tone: 'success' },
  reference: { label: 'Referência de outro projeto', tone: 'warning' },
  discovered: { label: 'Descoberto', tone: 'neutral' },
  integration: { label: 'Integração', tone: 'neutral' },
  calculated: { label: 'Calculado', tone: 'neutral' },
  inferred: { label: 'Inferido', tone: 'warning' }
};

const FRESHNESS: Record<string, string> = { fresh: 'em dia', stale: 'desatualizado', unknown: 'sem data' };

const channelLabel = (delivery: ContextDelivery) =>
  `${CHANNELS[delivery.channel] ?? delivery.channel}${delivery.client ? ` · ${delivery.client}` : ''}`;

/**
 * Com base em quê a IDE e o fluxo de engenharia responderam: o pacote de contexto de cada entrega, item a item. O motor nunca guardou o
 * texto entregue, então esta seção mostra a origem, a classificação, a atualidade e o hash, nunca o conteúdo.
 */
export function ContextDeliveriesSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const deliveries = useAsyncResource(
    useCallback(() => readContextDeliveries(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );

  return (
    <PageSection
      title="Contexto entregue"
      description="O contexto que o Spock entregou a IDEs e ao fluxo de engenharia, com a origem de cada item. O texto não é guardado."
      action={
        <Button type="button" variant="outlined" size="small" onClick={() => deliveries.reload?.()}>
          Ler de novo
        </Button>
      }
    >
      <ResourceView
        resource={deliveries}
        loading="Lendo as entregas de contexto…"
        fallbackError="Não foi possível ler as entregas de contexto."
      >
        {(items) =>
          items.length === 0 ? (
            <InlineNotice tone="info">
              Nenhum pacote de contexto foi entregue a este projeto ainda. Quando uma IDE ou o fluxo de engenharia
              pedir, ele aparece aqui.
            </InlineNotice>
          ) : (
            <ul className={styles.rows} aria-label="Entregas de contexto">
              {items.map((delivery) => (
                <Delivery key={delivery.id} delivery={delivery} />
              ))}
            </ul>
          )
        }
      </ResourceView>
    </PageSection>
  );
}

function omittedMeta(delivery: ContextDelivery): string {
  const codes = summarizeOmissionCodes(delivery.omittedItems);
  if (codes) return ` · ${delivery.omittedItems.length} de fora: ${codes}`;
  // Registros antigos só têm a contagem de orçamento.
  if (delivery.omitted > 0) return ` · ${delivery.omitted} item(ns) ficaram de fora pelo orçamento`;
  return '';
}

function Delivery({ delivery }: { delivery: ContextDelivery }) {
  return (
    <li className={styles.row} aria-label={`Entrega ${delivery.id}`}>
      <span className={styles.rowTitle}>{channelLabel(delivery)}</span>{' '}
      <StatusChip tone="info">{delivery.intent}</StatusChip>{' '}
      {delivery.reused ? <StatusChip tone="neutral">Reaproveitado</StatusChip> : null}
      <br />
      <span className={styles.meta}>
        {formatEngineDate(delivery.deliveredAt)} · {delivery.usedTokens} de {delivery.budgetTokens} tokens
        {delivery.focus ? ` · foco ${delivery.focus.value}` : ''}
        {omittedMeta(delivery)}
      </span>
      <ContextSelectionSummary
        selection={delivery.selection}
        omitted={delivery.omittedItems}
        label={`Amplificação da entrega ${delivery.id}`}
      />
      <ul className={styles.rows} aria-label={`Itens da entrega ${delivery.id}`}>
        {delivery.sources.map((source) => {
          const classification = CLASSIFICATIONS[source.classification] ?? {
            label: source.classification,
            tone: 'neutral' as const
          };
          return (
            <li key={`${source.section}/${source.ref}`} className={styles.meta}>
              <span className={styles.mono}>{source.ref}</span> · {source.section}{' '}
              <StatusChip tone={classification.tone}>{classification.label}</StatusChip>{' '}
              {FRESHNESS[source.freshness] ?? source.freshness}
            </li>
          );
        })}
      </ul>
    </li>
  );
}
