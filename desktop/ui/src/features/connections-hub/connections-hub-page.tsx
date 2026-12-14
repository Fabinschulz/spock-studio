import { errorMessage, type EngineClient } from '@/shared/api';
import {
  Disclosure,
  EmptyState,
  ErrorState,
  InlineNotice,
  Page,
  PageSection,
  SkeletonCards
} from '@/shared/components';
import { useReturnFocus } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId, useMemo, useState } from 'react';
import { useNavigate } from 'react-router';

import styles from './connections-hub-page.module.scss';
import { HubCard } from './components/hub-card';
import { HubDetail } from './components/hub-detail';
import { HubOverviewMetrics } from './components/hub-overview-metrics';
import { HubRecheckAction } from './components/hub-recheck-action';
import { HubToolbar } from './components/hub-toolbar';
import { KIND_LABEL_PLURAL, recheckable } from './domain/hub-entry';
import { applyFilters, countByStatus, formatHubMeta, groupEntries, NO_FILTERS } from './domain/hub-filter';
import { useConnectionsHub } from './hooks/use-connections-hub';
import { createHubApi } from './service/hub-api';

export function ConnectionsHubPage({ client }: { client: EngineClient }) {
  const navigate = useNavigate();
  const api = useMemo(() => createHubApi(client), [client]);
  const { hub, now, entries, unavailable, busy, progress, checking, message, recheck, recheckAll } =
    useConnectionsHub(api);
  const [filters, setFilters] = useState(NO_FILTERS);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const triggerRef = useReturnFocus(selectedId);
  const detailId = useId();

  const visible = applyFilters(entries, filters);
  const groups = groupEntries(visible);
  const statusCounts = countByStatus(entries);
  // Uma conexão que sumiu da leitura (removida em outra tela) fecha o detalhe sozinha.
  const selected = entries.find((entry) => entry.id === selectedId) ?? null;
  const canRecheck = recheckable(entries).length > 0;

  return (
    <Page
      title="Visão geral"
      meta={
        hub.value
          ? `Inteligência · ${formatHubMeta(entries.length, statusCounts.attention)}`
          : 'Inteligência'
      }
      description="Serviços, nuvem e modelos deste computador."
      details="Conferir só lê do provedor e registra o resultado. Credenciais ficam protegidas aqui e não aparecem na tela. Conectar, vincular e remover continuam em Serviços, Nuvem e Modelos de IA."
      actions={
        hub.value && canRecheck ? (
          <HubRecheckAction busy={busy} progress={progress} onRecheckAll={() => void recheckAll()} />
        ) : null
      }
      width="wide"
    >
      {!hub.settled ? <SkeletonCards label="Lendo as conexões…" cards={8} /> : null}
      {hub.settled && hub.value === null ? (
        <ErrorState onRetry={hub.reload}>{errorMessage(hub.error, 'Não foi possível ler as conexões.')}</ErrorState>
      ) : null}

      {hub.value ? (
        <>
          {unavailable.length > 0 ? (
            <InlineNotice tone="warning" title="Parte das conexões não pôde ser lida">
              Faltou ler: {unavailable.map((kind) => KIND_LABEL_PLURAL[kind]).join(', ')}. O que aparece abaixo está
              completo, mas não inclui isso.{' '}
              <Button type="button" variant="text" size="small" onClick={hub.reload}>
                Ler de novo
              </Button>
            </InlineNotice>
          ) : null}
          {message ? <InlineNotice tone="warning">{message}</InlineNotice> : null}

          <HubToolbar entries={entries} filters={filters} onChange={setFilters} />
          {entries.length > 0 ? <HubOverviewMetrics counts={statusCounts} /> : null}

          <div className={styles.container}>
            <div className={cn(styles.body, selected && styles.withDetail)}>
              {selected ? (
                <HubDetail
                  key={selected.id}
                  id={detailId}
                  entry={selected}
                  now={now}
                  busy={busy}
                  checking={checking === selected.id}
                  onRecheck={() => void recheck(selected)}
                  onClose={() => setSelectedId(null)}
                />
              ) : null}

              <div className={styles.list}>
                {entries.length === 0 ? (
                  <EmptyState
                    title="Nenhuma conexão ainda"
                    action={
                      <div className={styles.emptyActions}>
                        <Button type="button" variant="contained" onClick={() => navigate(pathTo('integrations'))}>
                          Conectar um serviço
                        </Button>
                        <Button type="button" variant="outlined" onClick={() => navigate(pathTo('cloud'))}>
                          Adicionar conta na nuvem
                        </Button>
                        <Button type="button" variant="outlined" onClick={() => navigate(pathTo('connectionsModels'))}>
                          Configurar modelo de IA
                        </Button>
                      </div>
                    }
                  >
                    Comece por um destes. Você pode voltar aqui para conferir se tudo está funcionando.
                  </EmptyState>
                ) : groups.length === 0 ? (
                  <EmptyState
                    action={
                      <Button type="button" variant="outlined" size="small" onClick={() => setFilters(NO_FILTERS)}>
                        Limpar filtros
                      </Button>
                    }
                  >
                    Nenhuma conexão combina com a busca e os filtros escolhidos.
                  </EmptyState>
                ) : (
                  groups.map((group) => {
                    const title = `${group.title} (${group.entries.length})`;
                    const cards = (
                      <ul className={styles.cards}>
                        {group.entries.map((entry) => (
                          <HubCard
                            key={entry.id}
                            entry={entry}
                            selected={entry.id === selected?.id}
                            detailId={detailId}
                            buttonRef={triggerRef(entry.id)}
                            onSelect={() => setSelectedId(entry.id === selected?.id ? null : entry.id)}
                          />
                        ))}
                      </ul>
                    );
                    // Com atenção à vista, o resto fica recolhido: o caminho principal é o que precisa de ação.
                    const collapseSecondary =
                      group.id !== 'attention' && groups.some((entry) => entry.id === 'attention');
                    if (collapseSecondary) {
                      return (
                        <Disclosure key={group.id} summary={title}>
                          {cards}
                        </Disclosure>
                      );
                    }
                    return (
                      <PageSection key={group.id} title={title}>
                        {cards}
                      </PageSection>
                    );
                  })
                )}
              </div>
            </div>
          </div>
        </>
      ) : null}
    </Page>
  );
}
