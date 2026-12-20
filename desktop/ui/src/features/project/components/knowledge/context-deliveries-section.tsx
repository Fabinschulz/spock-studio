import type { EngineClient } from '@/shared/api';
import { EmptyState, PageSection, RefreshButton, ResourceView, SplitView } from '@/shared/components';
import { useAsyncResource, type Resource } from '@/shared/hooks';
import type { ContextDelivery, ContextDeliveryEffect } from '@/shared/schema';
import { useCallback, useRef, useState } from 'react';

import { filterDeliveries, hasFilters, NO_FILTERS, type DeliveryFilters } from '../../domain/delivery-filters';
import { toolWithVia } from '../../domain/delivery-labels';
import { runStates } from '../../domain/delivery-effect';
import { groupByDay, timeOfDay } from '../../domain/delivery-summary';
import { readContextDeliveries, readContextEffect } from '../../service/knowledge-registry-api';
import { DeliveriesEmpty } from '../deliveries/deliveries-empty';
import { DeliveryBreakdown } from '../deliveries/delivery-breakdown';
import { DeliveryDetail } from '../deliveries/delivery-detail';
import { DeliveryEffect } from '../deliveries/delivery-effect';
import { DeliveryList } from '../deliveries/delivery-list';
import { DeliverySummaryBar } from '../deliveries/delivery-summary-bar';
import { DeliveryToolbar } from '../deliveries/delivery-toolbar';

/** Largura do conteúdo (em rem) a partir da qual lista e detalhe ficam lado a lado; abaixo dela o detalhe vira gaveta. */
const SPLIT_AT = 52;

/**
 * Com base em quê a IDE e o fluxo de engenharia responderam: o pacote de contexto de cada entrega. O motor nunca guardou o
 * texto entregue, então a seção mostra a origem, a classificação, a atualidade e o hash, nunca o conteúdo.
 */
export function ContextDeliveriesSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const deliveries = useAsyncResource(
    useCallback(() => readContextDeliveries(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  const effect = useAsyncResource(
    useCallback(() => readContextEffect(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  // O instante de referência dos filtros de período e dos rótulos "Hoje" e "Ontem": renova quando a pessoa lê de novo.
  const [now, setNow] = useState(() => Date.now());
  const reload = () => {
    setNow(Date.now());
    deliveries.reload();
    effect.reload();
  };

  return (
    <PageSection
      title="Contexto entregue"
      description="O contexto entregue a IDEs e ao fluxo de engenharia, com a origem de cada item."
      action={<RefreshButton label="Ler de novo" onClick={reload} />}
    >
      <ResourceView
        resource={deliveries}
        loading="Lendo as entregas de contexto…"
        fallbackError="Não foi possível ler as entregas de contexto."
      >
        {(items) =>
          items.length === 0 ? <DeliveriesEmpty /> : <DeliveriesBoard deliveries={items} effect={effect} now={now} />
        }
      </ResourceView>
    </PageSection>
  );
}

function DeliveriesBoard({
  deliveries,
  effect,
  now
}: {
  deliveries: ContextDelivery[];
  effect: Resource<ContextDeliveryEffect>;
  now: number;
}) {
  const [filters, setFilters] = useState<DeliveryFilters>(NO_FILTERS);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const listRef = useRef<HTMLDivElement>(null);

  const matching = filterDeliveries(deliveries, filters, now);
  const days = groupByDay(matching, now);
  const ordered = days.flatMap((day) => day.items);
  // Um filtro novo pode tirar da lista a entrega aberta: o detalhe fecha em vez de mostrar algo que a lista não tem.
  const position = ordered.findIndex((delivery) => delivery.id === selectedId);
  const selected = position >= 0 ? ordered[position]! : null;

  const move = (to: number) => {
    const target = ordered[to];
    if (!target) return;
    setSelectedId(target.id);
    // A linha já existe: o foco vai com a seleção, para o teclado seguir a lista.
    [...(listRef.current?.querySelectorAll<HTMLElement>('[data-delivery-id]') ?? [])]
      .find((row) => row.dataset.deliveryId === target.id)
      ?.focus();
  };
  const close = () => {
    // O foco volta para a linha que abriu o detalhe, antes que ele saia da tela.
    listRef.current?.querySelector<HTMLElement>('[aria-current="true"]')?.focus();
    setSelectedId(null);
  };

  return (
    <>
      <DeliverySummaryBar deliveries={deliveries} />
      <DeliveryEffect effect={effect} />
      <DeliveryBreakdown effect={effect} />
      <DeliveryToolbar
        deliveries={deliveries}
        filters={filters}
        now={now}
        shown={matching.length}
        onChange={setFilters}
      />
      <SplitView
        title={
          selected ? `Entrega das ${timeOfDay(selected.deliveredAt)} · ${toolWithVia(selected)}` : 'Detalhe da entrega'
        }
        splitAt={SPLIT_AT}
        onClose={close}
        navigation={
          selected
            ? {
                position: `${position + 1} de ${ordered.length}`,
                onPrevious: position > 0 ? () => move(position - 1) : undefined,
                onNext: position < ordered.length - 1 ? () => move(position + 1) : undefined
              }
            : undefined
        }
        detail={
          selected ? (
            <DeliveryDetail
              key={selected.id}
              delivery={selected}
              runState={
                effect.status === 'ready' ? (runStates(effect.value).get(selected.runId ?? '') ?? null) : undefined
              }
            />
          ) : null
        }
      >
        {matching.length === 0 ? (
          <EmptyState>
            Nenhuma entrega com estes filtros.
            {hasFilters(filters) ? ' Remova um filtro acima para ver mais.' : ''}
          </EmptyState>
        ) : (
          <DeliveryList
            ref={listRef}
            days={days}
            selectedId={selected?.id ?? null}
            onSelect={(delivery) => setSelectedId(delivery.id)}
            onStep={(fromId, direction) => move(ordered.findIndex((delivery) => delivery.id === fromId) + direction)}
          />
        )}
      </SplitView>
    </>
  );
}
