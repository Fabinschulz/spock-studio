import { useProjectSelectionContext } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { EmptyState, MetricGrid, MetricItem, Page, ResourceView, SkeletonList } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import type { PortfolioProject } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useMemo } from 'react';
import { useNavigate } from 'react-router';

import { PortfolioTable } from './components/portfolio-table';
import { resolveOpenAction, type OpenAction } from './domain/open-project';
import { attentionSignals } from './domain/portfolio-signals';
import styles from './management.module.scss';
import { createManagementApi } from './service/management-api';

function portfolioMetrics(projects: readonly PortfolioProject[]) {
  let attention = 0;
  let withoutTool = 0;
  for (const project of projects) {
    if (attentionSignals(project.signals).length > 0) attention += 1;
    if (project.sources === 0) withoutTool += 1;
  }
  return { total: projects.length, attention, withoutTool };
}

/** Os pontos de atenção saem de regras fixas do motor, não de previsão. */
export function PortfolioPage({ client }: { client: EngineClient }) {
  const api = useMemo(() => createManagementApi(client), [client]);
  const load = useCallback(() => api.portfolio(), [api]);
  const portfolio = useAsyncResource(load);
  const { selected, recents, busy, openRecent, setSwitcherOpen } = useProjectSelectionContext();
  const navigate = useNavigate();

  async function open(recentId: string) {
    if (await openRecent(recentId)) navigate(pathTo('management'));
  }

  return (
    <Page
      title="Portfólio"
      meta="Projetos"
      description="Os projetos abertos neste computador, com quem pede atenção primeiro."
      details="Os pontos de atenção saem de regras fixas do motor, não de previsão. Abrir um projeto leva ao Andamento dele."
    >
      <ResourceView
        resource={portfolio}
        loading="Lendo o portfólio…"
        fallbackError="Não foi possível ler o portfólio."
        skeleton={<SkeletonList label="Lendo o portfólio…" rows={7} />}
      >
        {(value) =>
          value.projects.length === 0 ? (
            <EmptyState
              action={
                <Button type="button" variant="contained" onClick={() => setSwitcherOpen(true)}>
                  Escolher um projeto
                </Button>
              }
            >
              Nenhum projeto aberto neste computador ainda. Escolha um dos recentes ou abra uma pasta, e ele aparece
              aqui.
            </EmptyState>
          ) : (
            <PortfolioReady
              projects={value.projects}
              weeks={value.periodWeeks}
              actionOf={(project) => resolveOpenAction(project, selected, recents)}
              busy={busy}
              onOpen={(recentId) => void open(recentId)}
            />
          )
        }
      </ResourceView>
    </Page>
  );
}

function PortfolioReady({
  projects,
  weeks,
  actionOf,
  busy,
  onOpen
}: {
  projects: PortfolioProject[];
  weeks: number;
  actionOf: (project: PortfolioProject) => OpenAction;
  busy: boolean;
  onOpen: (recentId: string) => void;
}) {
  const metrics = portfolioMetrics(projects);
  return (
    <>
      <MetricGrid aria-label="Resumo do portfólio" density="compact" className={styles.metrics}>
        <MetricItem label="Projetos" value={metrics.total} />
        <MetricItem
          label="Com atenção"
          value={metrics.attention}
          tone={metrics.attention > 0 ? 'warning' : 'neutral'}
        />
        <MetricItem
          label="Sem ferramenta"
          value={metrics.withoutTool}
          tone={metrics.withoutTool > 0 ? 'info' : 'neutral'}
        />
      </MetricGrid>
      <PortfolioTable projects={projects} weeks={weeks} actionOf={actionOf} busy={busy} onOpen={onOpen} />
      {projects.length > 1 ? (
        <p className={styles.muted}>
          Para uma pergunta que cruza os projetos, use o{' '}
          <Button type="button" variant="text" size="small" href={pathTo('assistant')}>
            Assistente
          </Button>
          , em &quot;Vários projetos&quot;.
        </p>
      ) : null}
    </>
  );
}
