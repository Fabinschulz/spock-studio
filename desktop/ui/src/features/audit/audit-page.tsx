import { RefreshButton } from '@/shared/components/ui/molecules';
import { formatEngineDate } from '@/shared/utils';
import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { NoProjectState } from '@/features/project-selection';
import {
  Disclosure,
  EmptyState,
  ErrorState,
  MetricGrid,
  MetricItem,
  Page,
  PageSection,
  SkeletonList,
  StatusChip
} from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import { executionPath, pathTo } from '@/shared/routing';
import type { ProjectAuditEntry } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { Fragment, useState } from 'react';

import styles from './audit-page.module.scss';
import { formatAuditTrail } from './domain/format-audit';
import { useAudit } from './hooks/use-audit';

export function AuditPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  if (!project) {
    return (
      <Page title="Auditoria" meta="Engenharia">
        <NoProjectState />
      </Page>
    );
  }
  // A chave remonta a tela ao trocar de projeto: nada de um projeto aparece, nem por um instante, no outro.
  return (
    <Fragment key={project.projectId}>
      <Page
        title="Auditoria"
        meta={`Engenharia (${project.displayName})`}
        description={`${project.displayName} · o que mudou o acesso e as permissões neste projeto.`}
        details="Só leitura: a trilha só acrescenta. Nunca traz credencial nem texto de pedido ou de decisão."
      >
        <AuditView client={client} projectId={project.projectId} />
      </Page>
    </Fragment>
  );
}

function AuditView({ client, projectId }: { client: EngineClient; projectId: string }) {
  const [categories, setCategories] = useState<string[]>([]);
  const { state, loadMore, reload } = useAudit(client, projectId, categories);
  const { state: copied, copy } = useCopyToClipboard({ resetAfterMs: 4000 });
  const toggle = (category: string) =>
    setCategories((current) =>
      current.includes(category) ? current.filter((item) => item !== category) : [...current, category]
    );

  return (
    <PageSection
      title="Entradas"
      description="O que mudou e quando, sem identificar a pessoa."
      action={
        state.status !== 'loading' ? (
          <div className={styles.actions}>
            {state.status === 'ready' && state.entries.length > 0 ? (
              <Button
                type="button"
                variant="outlined"
                size="small"
                onClick={() => void copy(formatAuditTrail(state.entries, state.categories))}
              >
                {state.entries.length === 1 ? 'Copiar a entrada' : `Copiar as ${state.entries.length} entradas`}
              </Button>
            ) : null}
            <RefreshButton label="Ler de novo" onClick={reload} />
          </div>
        ) : null
      }
    >
      {state.status === 'loading' ? <SkeletonList label="Lendo a trilha de auditoria…" rows={8} /> : null}
      {state.status === 'error' ? <ErrorState onRetry={reload}>{state.message}</ErrorState> : null}
      {state.status === 'ready' ? (
        <>
          <p className={styles.meta} role="status">
            {copied === 'copied'
              ? 'Trilha copiada: só as entradas carregadas e filtradas, sem credencial nem pedido.'
              : null}
            {copied === 'failed' ? 'Não foi possível copiar. Selecione as entradas na tela e copie à mão.' : null}
          </p>
          <div className={styles.filters} role="group" aria-label="Categorias da auditoria">
            {state.categories
              .filter((category) => category.count > 0 || categories.includes(category.id))
              .map((category) => (
                <Button
                  key={category.id}
                  type="button"
                  size="small"
                  variant={categories.includes(category.id) ? 'contained' : 'outlined'}
                  aria-pressed={categories.includes(category.id)}
                  onClick={() => toggle(category.id)}
                >
                  {category.label} ({category.count})
                </Button>
              ))}
          </div>
          <AuditMetrics
            entries={state.entries}
            categories={state.categories}
            sources={state.sources}
            hasMore={state.next !== null}
          />
          {state.sources.some((source) => !source.available) ? (
            <p className={styles.warning}>
              Não foi possível ler:{' '}
              {state.sources
                .filter((source) => !source.available)
                .map((source) => source.label)
                .join(', ')}
              . O resto da trilha está completo.
            </p>
          ) : null}

          {state.entries.length === 0 ? (
            <EmptyState
              title={categories.length > 0 ? 'Nenhuma entrada destas categorias' : 'Auditoria vazia'}
              action={
                categories.length > 0 ? (
                  <Button type="button" variant="outlined" size="small" onClick={() => setCategories([])}>
                    Mostrar todas as categorias
                  </Button>
                ) : (
                  <Button type="button" variant="outlined" href={pathTo('security')}>
                    Ver segurança do projeto
                  </Button>
                )
              }
            >
              {categories.length > 0
                ? 'Troque o filtro ou mostre todas as categorias de novo.'
                : 'Mudanças de permissão e execuções aparecem aqui depois que algo relevante acontece.'}
            </EmptyState>
          ) : (
            <ol className={styles.entries} aria-label="Entradas da auditoria">
              {state.entries.map((entry) => (
                <EntryItem key={entry.id} entry={entry} label={labelOf(state.categories, entry.category)} />
              ))}
            </ol>
          )}

          {state.moreError ? <ErrorState>{state.moreError}</ErrorState> : null}
          {state.next !== null ? (
            <div className={styles.more}>
              <Button type="button" variant="outlined" onClick={loadMore} disabled={state.loadingMore}>
                {state.loadingMore ? 'Carregando…' : 'Ver mais antigas'}
              </Button>
            </div>
          ) : null}
        </>
      ) : null}
    </PageSection>
  );
}

function labelOf(categories: { id: string; label: string }[], id: string): string {
  return categories.find((category) => category.id === id)?.label ?? id;
}

function AuditMetrics({
  entries,
  categories,
  sources,
  hasMore
}: {
  entries: ProjectAuditEntry[];
  categories: { id: string; label: string; count: number }[];
  sources: { available: boolean }[];
  hasMore: boolean;
}) {
  const withCount = categories.filter((category) => category.count > 0).length;
  const unavailable = sources.filter((source) => !source.available).length;
  return (
    <MetricGrid aria-label="Resumo da auditoria" density="compact" className={styles.metrics}>
      <MetricItem
        label="Carregadas"
        value={entries.length}
        hint={hasMore ? 'Ainda há entradas mais antigas' : 'Tudo o que coube nesta leitura'}
      />
      <MetricItem label="Categorias com registro" value={withCount} />
      {unavailable > 0 ? (
        <MetricItem label="Fontes indisponíveis" value={unavailable} tone="warning" />
      ) : (
        <MetricItem label="Fontes lidas" value={sources.length} tone="success" />
      )}
    </MetricGrid>
  );
}

function EntryItem({ entry, label }: { entry: ProjectAuditEntry; label: string }) {
  const detail = entry.detail?.trim() ?? '';
  const showInline = detail.length > 0 && detail.length <= 120;
  return (
    <li className={styles.entry}>
      <div className={styles.entryHead}>
        <span className={styles.when}>{formatEngineDate(entry.at)}</span>
        <StatusChip tone="neutral">{label}</StatusChip>
      </div>
      <p className={styles.title}>{entry.title}</p>
      {showInline ? <p className={styles.meta}>{detail}</p> : null}
      {!showInline && detail ? (
        <Disclosure summary="Detalhe desta entrada">
          <p className={styles.meta}>{detail}</p>
        </Disclosure>
      ) : null}
      <p className={styles.reference}>
        {entry.source === 'journal' && entry.runId ? (
          <>
            Diário da execução <span className={styles.mono}>{entry.runId}</span> ·{' '}
            <Button type="button" variant="text" size="small" href={executionPath(entry.runId)}>
              Ver execução
            </Button>
          </>
        ) : null}
        {entry.source === 'audit' && entry.auditLine !== null ? (
          <>
            Arquivo de auditoria, linha <span className={styles.mono}>{entry.auditLine}</span>
          </>
        ) : null}
      </p>
    </li>
  );
}
