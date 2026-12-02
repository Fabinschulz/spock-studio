import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { EmptyState, Page } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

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
  const { sources, reloadAll } = useReviewCenter(client, project);
  const shown = project ? [sources.runs, sources.modernization, sources.infrastructure] : [sources.runs];
  const summary = summarize(shown.map((source) => source.state));

  return (
    <Page
      width="wide"
      title="Para revisar"
      description="O que espera uma decisão sua. Cada item abre a tela onde você decide."
      actions={
        <Button type="button" variant="outlined" disabled={summary.loading} onClick={reloadAll}>
          Ler de novo
        </Button>
      }
    >
      {summary.total > 0 && !summary.loading ? (
        <p role="status" className={styles.total}>
          {reviewTotalLabel(summary.total)}
        </p>
      ) : null}

      {summary.clear ? (
        <>
          <EmptyState>Nada esperando você.</EmptyState>
          <p className={styles.hint}>
            {project
              ? `O Spock conferiu as execuções de todos os projetos e, em ${project.displayName}, o plano de modernização e a infraestrutura.`
              : 'O Spock conferiu as execuções de todos os projetos.'}
          </p>
        </>
      ) : (
        <>
          <ReviewGroup source="runs" view={sources.runs} />
          {project ? (
            <>
              <ReviewGroup source="modernization" view={sources.modernization} description={MODERNIZATION_NOTE} />
              <ReviewGroup
                source="infrastructure"
                view={sources.infrastructure}
                description={`Planos de ${project.displayName} que o motor ainda aceita aplicar, lidos ao abrir esta tela.`}
              />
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
