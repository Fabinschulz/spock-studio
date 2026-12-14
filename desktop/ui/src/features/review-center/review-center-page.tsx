import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { EmptyState, MetricGrid, MetricItem, Page } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import { ReviewGroup } from './components/review-group';
import { reviewTotalLabel, summarize } from './domain/review-summary';
import { useReviewCenter } from './hooks/use-review-center';
import styles from './review-center-page.module.scss';

const MODERNIZATION_NOTE =
  'O Spock lê o plano ao abrir esta tela e confere cada passo contra o código do projeto, o que leva um instante. Depois só lê de novo quando você pedir.';

/**
 * Só reúne: cada item leva à tela que tem a decisão, e nada aqui aprova, recusa nem aplica. As execuções valem para todos
 * os projetos; o plano de modernização e a infraestrutura são do projeto aberto.
 */
export function ReviewCenterPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const navigate = useNavigate();
  const { sources, reloadAll } = useReviewCenter(client, project);
  const shown = project ? [sources.runs, sources.modernization, sources.infrastructure] : [sources.runs];
  const summary = summarize(shown.map((source) => source.state));

  const urgent = shown.reduce(
    (sum, source) =>
      sum + (source.state.status === 'ready' ? source.state.items.filter((item) => item.urgent).length : 0),
    0
  );

  return (
    <Page
      width="wide"
      title="Para revisar"
      meta="Operações"
      description="O que espera uma decisão sua. Cada item abre a tela onde você decide."
      actions={
        <Button type="button" variant="outlined" disabled={summary.loading} onClick={reloadAll}>
          Ler de novo
        </Button>
      }
    >
      {summary.total > 0 && !summary.loading ? (
        <>
          <MetricGrid aria-label="Resumo do que espera você" density="compact" className={styles.metrics}>
            <MetricItem label="Pendências" value={summary.total} tone="warning" />
            <MetricItem label="Urgentes" value={urgent} tone={urgent > 0 ? 'danger' : 'neutral'} />
          </MetricGrid>
          <p role="status" className={styles.total}>
            {reviewTotalLabel(summary.total)}
          </p>
        </>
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
        <p className={styles.hint}>
          Abra um projeto para ver também o plano de modernização e a aplicação de infraestrutura dele.
        </p>
      )}
    </Page>
  );
}
