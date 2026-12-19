import { zodResolver } from '@hookform/resolvers/zod';
import { FormProvider } from '@mariliz/ui-kit';

import type { McpStatus } from '@/features/agents';
import type { SelectedProject } from '@/features/project-selection';
import { InlineNotice } from '@/shared/components';
import { readHandoff, readHandoffTaskType } from '@/shared/routing';
import { useMemo, useState } from 'react';
import { useLocation } from 'react-router';

import {
  engineeringRequestFormDefaults,
  engineeringRequestFormSchema,
  type EngineeringRequestFormValues
} from '../domain/form-schema';
import type { ContextReviewState } from '../hooks/use-context-review';
import styles from '../engineering-request-page.module.scss';
import { AiPlanningSection } from './ai/ai-planning-section';
import { ContextReviewDrawer } from './context/context-review-drawer';
import { GoalSection } from './goal/goal-section';
import { RequestSummary } from './summary/request-summary';
import { StartActions } from './summary/start-actions';
import { WorkOptionsSection } from './options/work-options-section';

interface EngineeringRequestFormProps {
  project: SelectedProject;
  busy: boolean;
  error: string | null;
  /** Há modelo configurado? `null` até o motor responder. */
  modelConfigured: boolean | null;
  /** A ferramenta de IA da pessoa está ligada ao Spock neste projeto? É outra conexão que o modelo do motor. */
  mcp: McpStatus;
  onSubmit: (values: EngineeringRequestFormValues) => Promise<void>;
  review: ContextReviewState;
  onReview: (goal: string) => void;
}

/**
 * O pedido em duas colunas: à esquerda o que a pessoa decide (objetivo, como o Spock trabalha, IA); à direita, fixo, o
 * que vai acontecer ao iniciar. A prévia do que seria enviado abre numa gaveta e não empurra a tela.
 */
export function EngineeringRequestForm({
  project,
  busy,
  error,
  modelConfigured,
  mcp,
  onSubmit,
  review,
  onReview
}: EngineeringRequestFormProps) {
  const { state } = useLocation();
  const [previewOpen, setPreviewOpen] = useState(false);
  // Quem chegou pela entrada de pedidos já escreveu o objetivo: ele vem preenchido, e nada começa sem o clique.
  const defaults = useMemo(
    () => ({
      ...engineeringRequestFormDefaults,
      goal: readHandoff(state) ?? engineeringRequestFormDefaults.goal,
      taskType: readHandoffTaskType(state) ?? undefined
    }),
    [state]
  );

  return (
    <>
      <FormProvider<EngineeringRequestFormValues>
        defaultValues={defaults}
        resolver={zodResolver(engineeringRequestFormSchema)}
        onSubmit={onSubmit}
      >
        <div className={styles.layout}>
          <div className={styles.main}>
            <GoalSection />
            <WorkOptionsSection />
            <AiPlanningSection modelConfigured={modelConfigured} mcp={mcp} />
            {error ? (
              <InlineNotice tone="danger" title="Não foi possível iniciar">
                <p className={styles.noticeBody}>{error}</p>
                <p className={styles.noticeBody}>
                  O objetivo e as opções continuam aqui: corrija o que for preciso e tente de novo.
                </p>
              </InlineNotice>
            ) : null}
          </div>
          <div className={styles.side}>
            <RequestSummary project={project} />
            <StartActions
              busy={busy}
              reviewing={review.status === 'loading'}
              onReview={(goal) => {
                setPreviewOpen(true);
                onReview(goal);
              }}
            />
          </div>
        </div>
      </FormProvider>
      <ContextReviewDrawer open={previewOpen} onClose={() => setPreviewOpen(false)} state={review} />
    </>
  );
}
