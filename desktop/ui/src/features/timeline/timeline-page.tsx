import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import {
  EmptyState,
  ErrorState,
  MetricGrid,
  MetricItem,
  Page,
  PageSection,
  ResourceView,
  SkeletonList
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { Fragment, useCallback, useState } from 'react';
import { Link } from 'react-router';

import { SessionTraces } from './components/session-traces';
import { TimelineEvents } from './components/timeline-events';
import { useTimeline } from './hooks/use-timeline';
import { readTraces } from './service/timeline-api';
import styles from './timeline-page.module.scss';

/** Só leitura: cada área continua guardando o que é dela, e a linha do tempo só junta. */
export function TimelinePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  if (!project) {
    return (
      <Page title="Linha do tempo" meta="Engenharia">
        <NoProjectState />
      </Page>
    );
  }
  // A chave remonta a tela ao trocar de projeto: nada de um projeto aparece, nem por um instante, no outro.
  return (
    <Fragment key={project.projectId}>
      <Page
        title="Linha do tempo"
        meta={`Engenharia (${project.displayName})`}
        description={`${project.displayName} · o que aconteceu no projeto, do mais recente ao mais antigo.`}
        details="Só leitura: cada área continua guardando o que é dela."
      >
        <TracesView client={client} projectId={project.projectId} />
        <TimelineView client={client} projectId={project.projectId} />
      </Page>
    </Fragment>
  );
}

function TimelineView({ client, projectId }: { client: EngineClient; projectId: string }) {
  const [kinds, setKinds] = useState<string[]>([]);
  const { state, loadMore, reload } = useTimeline(client, projectId, kinds);
  const toggle = (kind: string) =>
    setKinds((current) => (current.includes(kind) ? current.filter((item) => item !== kind) : [...current, kind]));

  return (
    <PageSection
      title="Acontecimentos"
      action={
        state.status !== 'loading' ? (
          <Button type="button" variant="outlined" size="small" onClick={reload}>
            Ler de novo
          </Button>
        ) : null
      }
    >
      {state.status === 'loading' ? <SkeletonList label="Lendo a linha do tempo…" rows={8} /> : null}
      {state.status === 'error' ? <ErrorState onRetry={reload}>{state.message}</ErrorState> : null}
      {state.status === 'ready' ? (
        <>
          <TimelineMetrics events={state.events} sources={state.sources} kinds={kinds} hasMore={state.next !== null} />
          <div className={styles.filters} role="group" aria-label="Tipos de acontecimento">
            {state.sources.map((source) => (
              <Button
                key={source.kind}
                type="button"
                size="small"
                variant={kinds.includes(source.kind) ? 'contained' : 'outlined'}
                aria-pressed={kinds.includes(source.kind)}
                onClick={() => toggle(source.kind)}
              >
                {source.label} ({source.count})
              </Button>
            ))}
          </div>
          {state.sources.some((source) => !source.available) ? (
            <p className={styles.warning} role="status">
              Não foi possível ler:{' '}
              {state.sources
                .filter((source) => !source.available)
                .map((source) => source.label)
                .join(', ')}
              . O resto da linha do tempo está completo.
            </p>
          ) : null}

          {state.events.length === 0 ? (
            <EmptyState
              title={kinds.length > 0 ? 'Nenhum acontecimento destes tipos' : 'Linha do tempo vazia'}
              action={
                kinds.length > 0 ? (
                  <Button type="button" variant="outlined" size="small" onClick={() => setKinds([])}>
                    Mostrar todos os tipos
                  </Button>
                ) : (
                  <Button type="button" variant="contained" component={Link} to={pathTo('cycle')}>
                    Ver o ciclo de engenharia
                  </Button>
                )
              }
            >
              {kinds.length > 0
                ? 'Troque o filtro ou mostre todos os tipos de novo.'
                : 'Pedidos, decisões e riscos aparecem aqui depois que o projeto começa a se mover.'}
            </EmptyState>
          ) : (
            <TimelineEvents events={state.events} label="Acontecimentos do projeto" />
          )}

          {state.moreError ? <ErrorState>{state.moreError}</ErrorState> : null}
          {state.next !== null ? (
            <div className={styles.more}>
              <Button type="button" variant="outlined" onClick={loadMore} disabled={state.loadingMore}>
                {state.loadingMore ? 'Carregando…' : 'Ver mais antigos'}
              </Button>
            </div>
          ) : null}
        </>
      ) : null}
    </PageSection>
  );
}

function TimelineMetrics({
  events,
  sources,
  kinds,
  hasMore
}: {
  events: { level: string }[];
  sources: { count: number; available: boolean }[];
  kinds: string[];
  hasMore: boolean;
}) {
  const catalogued = sources.reduce((total, source) => total + source.count, 0);
  const attention = events.filter((event) => event.level === 'attention' || event.level === 'problem').length;
  const unavailable = sources.filter((source) => !source.available).length;
  return (
    <MetricGrid aria-label="Resumo dos acontecimentos" density="compact" className={styles.metrics}>
      <MetricItem
        label="Nesta lista"
        value={events.length}
        hint={hasMore ? 'Ainda há registros mais antigos' : kinds.length > 0 ? 'Com os filtros ativos' : 'Nesta leitura'}
      />
      <MetricItem label="No catálogo" value={catalogued} hint="Soma por tipo de acontecimento" />
      <MetricItem
        label="Pedem atenção"
        value={attention}
        tone={attention > 0 ? 'warning' : 'neutral'}
        hint="Atenção ou problema"
      />
      {unavailable > 0 ? <MetricItem label="Fontes incompletas" value={unavailable} tone="warning" /> : null}
    </MetricGrid>
  );
}

function TracesView({ client, projectId }: { client: EngineClient; projectId: string }) {
  const traces = useAsyncResource(useCallback(() => readTraces(client, projectId), [client, projectId]));
  return (
    <PageSection
      title="Sessões da IDE"
      description="O que cada sessão da IDE fez neste projeto e o que o Spock não viu."
    >
      <ResourceView
        resource={traces}
        loading="Lendo as sessões da IDE…"
        fallbackError="Não foi possível ler as sessões da IDE."
      >
        {(data) => <SessionTraces data={data} />}
      </ResourceView>
    </PageSection>
  );
}
