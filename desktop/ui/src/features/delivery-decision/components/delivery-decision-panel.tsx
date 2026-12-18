import type { EngineClient } from '@/shared/api';
import { ErrorState, InlineNotice, ResourceView, SurfaceCard } from '@/shared/components/ui';
import { useAction } from '@/shared/hooks';
import type { CriticalAnalysis, DecisionKind } from '@/shared/schema/delivery-decision';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useId, useState } from 'react';

import { useDeliveryDecision } from '../hooks/use-delivery-decision';
import {
  analyzeDelivery,
  decide,
  evaluateLesson,
  promoteLesson,
  rejectLesson,
  versionLesson,
  type DecisionInput
} from '../service/delivery-decision-api';
import { DecisionForm } from './decision-form';
import { HistorySection } from './history-section';
import { LessonsSection } from './lessons-section';
import styles from './delivery-decision-panel.module.scss';

interface DeliveryDecisionPanelProps {
  client: EngineClient;
  projectId: string;
  /** A chave do ticket: é com ela que o motor acha a tarefa do ciclo. */
  taskKey: string | null;
  /** Avisa quem mostra o estado da tarefa que uma decisão ou lição mudou algo: o resumo dele precisa reler. */
  onChanged?: () => void;
  /** O cartão "Fim da entrega" já traz aprovar, pedir alterações e rejeitar: aqui ficam só o histórico e as lições, para a decisão não existir em dois lugares. */
  decisionsInCard?: boolean;
}

/**
 * A decisão da pessoa sobre a entrega. São três coisas diferentes e só uma é do Spock: aprovar a avaliação dele; pedir alterações ou rejeitar a
 * implementação (que reabre só os passos afetados); e, fora daqui, aprovar o pull request e fazer o merge, que ficam no provedor.
 */
export function DeliveryDecisionPanel({
  client,
  projectId,
  taskKey,
  onChanged,
  decisionsInCard = false
}: DeliveryDecisionPanelProps) {
  const titleId = useId();
  const resource = useDeliveryDecision(client, projectId, taskKey);
  const [open, setOpen] = useState<DecisionKind | null>(null);
  const [analysis, setAnalysis] = useState<CriticalAnalysis | null>(null);
  const { reload } = resource;
  const afterAction = useCallback(() => {
    reload();
    onChanged?.();
  }, [reload, onChanged]);
  const { busy, error, notice, run } = useAction(afterAction);

  if (!taskKey) return null;

  const ready = resource.status === 'ready' ? resource.value : null;
  const task = ready?.task ?? null;

  const choose = (kind: DecisionKind) => {
    setOpen(kind);
    setAnalysis(null);
    if (kind === 'approve_evaluation' || !task) return;
    // A análise só lê e calcula: a pessoa a vê antes de decidir, e nada é reaberto até ela confirmar.
    void run(() => analyzeDelivery(client, projectId, task.taskId), 'Não consegui analisar a entrega agora.', {
      success: (result) => {
        setAnalysis(result);
        return null;
      }
    });
  };

  const submit = async (input: DecisionInput) => {
    if (!task) return;
    const done = await run(() => decide(client, projectId, task.taskId, input), 'Não consegui registrar a decisão.', {
      success: (result) =>
        result.created
          ? input.kind === 'approve_evaluation'
            ? 'Avaliação aprovada. O pull request continua no provedor.'
            : 'Decisão registrada e os passos afetados foram reabertos.'
          : 'Esta decisão já estava registrada: nada foi repetido.'
    });
    if (done) {
      setOpen(null);
      setAnalysis(null);
    }
  };

  const lessonActions = {
    busy,
    evaluate: (lessonId: string) =>
      void run(() => evaluateLesson(client, projectId, lessonId), 'Não consegui rodar o eval da lição.', {
        success: (lesson) => `Eval da lição: ${lesson.verdict ?? 'sem veredito'}.`
      }),
    version: (lessonId: string) =>
      void run(() => versionLesson(client, projectId, lessonId), 'Não consegui registrar a versão da lição.', {
        success: () => 'Versão registrada.'
      }),
    promote: (lessonId: string, approval: string) =>
      void run(() => promoteLesson(client, projectId, lessonId, approval), 'Não consegui promover a lição.', {
        success: () => 'Lição promovida com a sua aprovação.'
      }),
    reject: (lessonId: string, note: string) =>
      void run(() => rejectLesson(client, projectId, lessonId, note), 'Não consegui rejeitar a lição.', {
        success: () => 'Lição rejeitada. Nada foi alterado nas instruções do projeto.'
      })
  };

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.panel}>
      <header className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Sua decisão sobre a entrega
        </h2>
      </header>

      <ResourceView
        resource={resource}
        loading="Lendo as decisões da entrega…"
        fallbackError="Não consegui ler as decisões."
      >
        {(value) =>
          value === null ? (
            <p className={styles.muted}>
              Esta tarefa ainda não entrou no ciclo de entrega do Spock: não há avaliação para aprovar nem rejeitar.
            </p>
          ) : (
            <>
              <ul className={styles.scope} aria-label="O que cada decisão significa">
                <li className={styles.scopeItem}>
                  <strong>Aprovar a avaliação do Spock</strong>
                  <p>Você concorda com o que o Spock mediu. Não aprova o pull request.</p>
                </li>
                <li className={`${styles.scopeItem} ${styles.scopeOutside}`}>
                  <strong>Aprovar o pull request</strong>
                  <p>No painel do pull request, com a própria confirmação.</p>
                </li>
                <li className={`${styles.scopeItem} ${styles.scopeOutside}`}>
                  <strong>Fazer o merge</strong>
                  <p>No painel do pull request, com a própria confirmação.</p>
                </li>
              </ul>

              {value.iterations.exhausted ? (
                <InlineNotice tone="warning" title="Limite de iterações atingido">
                  As {value.iterations.maxIterations} iterações permitidas foram usadas. O Spock não reabre sozinho de
                  novo: decida se assume à mão ou sobe o limite ao rejeitar.
                </InlineNotice>
              ) : null}

              {decisionsInCard ? (
                <p className={styles.muted}>A sua decisão sobre esta entrega fica no cartão “Fim da entrega”, acima.</p>
              ) : open === null ? (
                <div className={styles.actions}>
                  <Button variant="contained" disabled={busy} onClick={() => choose('approve_evaluation')}>
                    Aprovar avaliação do Spock
                  </Button>
                  <Button variant="outlined" disabled={busy} onClick={() => choose('request_changes')}>
                    Pedir alterações
                  </Button>
                  <Button variant="outlined" color="error" disabled={busy} onClick={() => choose('reject')}>
                    Rejeitar
                  </Button>
                </div>
              ) : (
                <DecisionForm
                  key={open}
                  kind={open}
                  analysis={analysis}
                  exhausted={value.iterations.exhausted}
                  maxIterations={value.iterations.maxIterations}
                  busy={busy}
                  onSubmit={(input) => void submit(input)}
                  onCancel={() => {
                    setOpen(null);
                    setAnalysis(null);
                  }}
                />
              )}

              {error ? <ErrorState>{error}</ErrorState> : null}
              {notice ? (
                <InlineNotice tone="success" role="status">
                  {notice.text}
                </InlineNotice>
              ) : null}

              <section className={styles.section} aria-label="Decisões">
                <h3 className={styles.subtitle}>Decisões já tomadas</h3>
                <HistorySection decisions={value.iterations.decisions} />
              </section>

              <section className={styles.section} aria-label="Lições">
                <h3 className={styles.subtitle}>Lições propostas</h3>
                <LessonsSection lessons={value.lessons} actions={lessonActions} />
              </section>
            </>
          )
        }
      </ResourceView>
    </SurfaceCard>
  );
}
