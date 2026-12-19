import { RefreshButton } from '@/shared/components/ui/molecules';
import { ContextSelectionSummary, intentLabel, sectionLabel } from '@/features/context';
import type { EngineClient } from '@/shared/api';
import { EmptyState, LinkButton, PageSection, ResourceView, StatusChip, type Tone } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { ContextDelivery } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { useCallback, useState } from 'react';

import { readContextDeliveries } from '../../service/knowledge-registry-api';
import styles from './context-deliveries-section.module.scss';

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

/** Itens por entrega antes do "Ver todas": uma entrega pode trazer dezenas, e a lista é para conferir, não para rolar. */
const VISIBLE_SOURCES = 10;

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
      description="O contexto entregue a IDEs e ao fluxo de engenharia, com a origem de cada item."
      action={<RefreshButton label="Ler de novo" onClick={() => deliveries.reload?.()} />}
    >
      <ResourceView
        resource={deliveries}
        loading="Lendo as entregas de contexto…"
        fallbackError="Não foi possível ler as entregas de contexto."
      >
        {(items) =>
          items.length === 0 ? (
            <EmptyState>
              Nenhum pacote de contexto foi entregue a este projeto ainda. Quando uma IDE ou o fluxo de engenharia
              pedir, ele aparece aqui.
            </EmptyState>
          ) : (
            <ul className={styles.deliveries} aria-label="Entregas de contexto">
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

function omittedCount(delivery: ContextDelivery): number {
  // Registros antigos só têm a contagem de orçamento, sem a lista dos omitidos.
  return delivery.omittedItems.length > 0 ? delivery.omittedItems.length : delivery.omitted;
}

function TokenBudget({ used, budget }: { used: number; budget: number }) {
  const text = `${used} de ${budget} tokens`;
  const ratio = budget > 0 ? Math.min(1, used / budget) : 0;
  return (
    <span className={styles.budget}>
      <span
        className={styles.track}
        role="meter"
        aria-label="Orçamento de tokens usado"
        aria-valuemin={0}
        aria-valuemax={budget}
        aria-valuenow={Math.min(used, budget)}
        aria-valuetext={text}
      >
        <span className={styles.fill} style={{ inlineSize: `${ratio * 100}%` }} />
      </span>
      <span className={styles.figure}>{text}</span>
    </span>
  );
}

function Delivery({ delivery }: { delivery: ContextDelivery }) {
  const [open, setOpen] = useState(false);
  const [allSources, setAllSources] = useState(false);
  const detailId = `delivery-detail-${delivery.id}`;
  const outside = omittedCount(delivery);
  const piecesUsed = delivery.selection.filter((entry) => entry.state === 'used').length;
  const sources = allSources ? delivery.sources : delivery.sources.slice(0, VISIBLE_SOURCES);
  const hidden = delivery.sources.length - sources.length;

  return (
    <li className={styles.delivery} aria-label={`Entrega ${delivery.id}`}>
      <div className={styles.line}>
        <span className={styles.when}>{formatEngineDate(delivery.deliveredAt)}</span>
        <span className={styles.tool} title={channelLabel(delivery)}>
          {channelLabel(delivery)}
        </span>
        <span className={styles.intent}>{intentLabel(delivery.intent)}</span>
        <TokenBudget used={delivery.usedTokens} budget={delivery.budgetTokens} />
        {delivery.selection.length > 0 ? (
          <span className={styles.indicator}>
            {piecesUsed} de {delivery.selection.length} peças usadas
          </span>
        ) : null}
        {outside > 0 ? (
          <span className={styles.indicator}>
            {outside} {outside === 1 ? 'item fora' : 'itens fora'}
          </span>
        ) : null}
        {delivery.reused ? <StatusChip tone="neutral">Reaproveitado</StatusChip> : null}
        <LinkButton
          className={styles.toggle}
          aria-expanded={open}
          aria-controls={detailId}
          aria-label={`${open ? 'Ocultar' : 'Ver'} detalhes da entrega ${delivery.id}`}
          onClick={() => setOpen((value) => !value)}
        >
          {open ? 'Ocultar detalhes' : 'Ver detalhes'}
        </LinkButton>
      </div>

      {open ? (
        <div id={detailId} className={styles.detail}>
          <p className={styles.meta}>
            {delivery.focus ? `foco ${delivery.focus.value}` : 'sem foco definido'}
            {outside > 0 && delivery.omittedItems.length === 0
              ? ` · ${outside} item(ns) ficaram de fora pelo orçamento`
              : ''}
          </p>
          <ContextSelectionSummary
            selection={delivery.selection}
            omitted={delivery.omittedItems}
            label={`Amplificação da entrega ${delivery.id}`}
            explainPieces
          />
          <ul className={styles.sources} aria-label={`Itens da entrega ${delivery.id}`}>
            {sources.map((source) => {
              const classification = CLASSIFICATIONS[source.classification] ?? {
                label: source.classification,
                tone: 'neutral' as const
              };
              return (
                <li key={`${source.section}/${source.ref}`} className={styles.source}>
                  <span className={styles.mono}>{source.ref}</span>
                  <span>{sectionLabel(source.section)}</span>
                  <StatusChip tone={classification.tone}>{classification.label}</StatusChip>
                  <span>{FRESHNESS[source.freshness] ?? source.freshness}</span>
                </li>
              );
            })}
          </ul>
          {hidden > 0 ? (
            <LinkButton onClick={() => setAllSources(true)}>Ver todas ({delivery.sources.length})</LinkButton>
          ) : null}
        </div>
      ) : null}
    </li>
  );
}
