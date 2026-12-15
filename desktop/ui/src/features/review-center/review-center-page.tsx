import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { Disclosure, EmptyState, Page, StatusChip } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button, ReloadCircleIcon } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import { ReviewGlance } from './components/review-glance';
import { ReviewGroup } from './components/review-group';
import { reviewDetails } from './domain/review-journey';
import { glanceFromSources } from './domain/review-readings';
import { summarize } from './domain/review-summary';
import { useReviewCenter } from './hooks/use-review-center';
import styles from './review-center-page.module.scss';

const MODERNIZATION_NOTE =
  'O Spock lê o plano ao abrir esta tela e confere cada passo contra o código do projeto, o que leva um instante. Depois só lê de novo quando você pedir.';

function reviewMetaLabel(total: number): string {
  return total === 1 ? 'Operações · 1 pendência' : `Operações · ${total} pendências`;
}

/**
 * Só reúne: cada item leva à tela que tem a decisão, e nada aqui aprova, recusa nem aplica. As execuções valem para todos
 * os projetos; o plano de modernização e a infraestrutura são do projeto aberto.
 */
export function ReviewCenterPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const navigate = useNavigate();
  const { sources, reloadAll } = useReviewCenter(client, project);
  const hasProject = project !== null;
  const shown = hasProject ? [sources.runs, sources.modernization, sources.infrastructure] : [sources.runs];
  const summary = summarize(shown.map((source) => source.state));
  const counts = glanceFromSources(
    {
      runs: sources.runs.state,
      modernization: sources.modernization.state,
      infrastructure: sources.infrastructure.state
    },
    hasProject
  );

  return (
    <Page
      width="wide"
      title="Para revisar"
      meta={
        summary.loading ? (
          'Operações'
        ) : summary.clear ? (
          <>
            Operações · <StatusChip tone="success">Em dia</StatusChip>
          </>
        ) : (
          reviewMetaLabel(summary.total)
        )
      }
      description="O que espera uma decisão sua. Cada item abre a tela onde você decide."
      details={reviewDetails()}
      actions={
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          aria-label="Ler de novo"
          disabled={summary.loading}
          onClick={reloadAll}
        >
          <ReloadCircleIcon fontSize="small" aria-hidden="true" />
        </Button>
      }
    >
      {summary.total > 0 && !summary.loading ? (
        <ReviewGlance counts={counts} total={summary.total} hasProject={hasProject} />
      ) : null}

      {summary.clear ? (
        <EmptyState
          action={
            <div className={styles.emptyActions}>
              <Button type="button" variant="contained" onClick={() => navigate(pathTo('engineeringRequest'))}>
                Fazer um pedido
              </Button>
              <Button type="button" variant="outlined" onClick={() => navigate(pathTo('home'))}>
                Ir ao Centro
              </Button>
            </div>
          }
        >
          Nada esperando você.{' '}
          {project
            ? `O Spock conferiu as execuções de todos os projetos e, em ${project.displayName}, o plano de modernização e a infraestrutura.`
            : 'O Spock conferiu as execuções de todos os projetos.'}
        </EmptyState>
      ) : (
        <>
          <ReviewGroup source="runs" view={sources.runs} />
          {project ? (
            <>
              <ReviewGroup source="modernization" view={sources.modernization} description={MODERNIZATION_NOTE} />
              <ReviewGroup source="infrastructure" view={sources.infrastructure} />
            </>
          ) : null}
        </>
      )}

      {project ? null : (
        <Disclosure summary="Plano de modernização e infraestrutura">
          Abra um projeto para ver também o plano de modernização e a aplicação de infraestrutura dele.
        </Disclosure>
      )}
    </Page>
  );
}
