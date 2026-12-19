import type { EngineClient } from '@/shared/api';
import { InlineNotice, StatusChip, SurfaceCard } from '@/shared/components/ui';
import { useAsyncResource, type Resource } from '@/shared/hooks';
import type { ContextDelivery, DeliveryEvaluation } from '@/shared/schema';
import type { PipelineTask } from '@/shared/schema/pipeline';
import { useResultReveal } from '@/shared/motion';
import { useCallback, useId, useMemo, useRef, type ReactNode } from 'react';

import type { CycleStage } from '../../domain/cycle-stages';
import type { DeliveryEnd, DeliveryEndPhase } from '../../domain/delivery-end';
import { contextDeliveryIdOf, deriveDeliveryResult, reviewIdOf } from '../../domain/delivery-result';
import type { DeliveryResultModel, Reading, SectionId } from '../../domain/delivery-result-types';
import { readContextDelivery, readDeliveryEvaluation } from '../../service/cycle-api';
import { DeliveryResultSection } from './delivery-result-section';
import styles from './delivery-result.module.scss';

interface DeliveryResultProps {
  client: EngineClient;
  projectId: string;
  task: PipelineTask;
  stages: readonly CycleStage[];
  title?: string | null;
  /** Em que pé está o fim da entrega, quando a avaliação já terminou: o mesmo cartão passa a ser o "Fim da entrega". */
  end?: DeliveryEnd | null;
  /** As ações da pessoa no fim da entrega; só entram junto de `end`. */
  endActions?: ReactNode;
}

/**
 * As leituras que só existem depois que a avaliação chega do motor: cobertura, qualidade, confiança e riscos. Só elas entram
 * quando a avaliação fica pronta; o que já estava no painel (alterações, progresso, PR) não se mexe.
 */
const EVALUATED_SECTIONS: readonly SectionId[] = ['coverage', 'quality', 'confidence', 'risks'];
const END_TONE: Record<DeliveryEndPhase, 'warning' | 'info'> = {
  awaiting_decision: 'warning',
  approved: 'info',
  changes_requested: 'info',
  exhausted: 'warning'
};
const reveal = {
  cards: EVALUATED_SECTIONS.map((id) => `[data-section="${id}"]`).join(','),
  conclusions: EVALUATED_SECTIONS.map((id) => `[data-section="${id}"] [data-verdict]`).join(',')
};

/** Sem identificador não há o que ler (`absent`); com ele, a leitura pode estar em andamento ou ter falhado. */
function reading<T>(id: string | null, resource: Resource<T | null>): Reading<T> {
  if (id === null) return { state: 'absent' };
  if (resource.status === 'loading') return { state: 'loading' };
  if (resource.status === 'error' || resource.value === null) return { state: 'unavailable' };
  return { state: 'ready', value: resource.value };
}

/**
 * O resultado da tarefa na própria conversa: lê a avaliação da entrega e o registro do contexto (só leitura, só quando o ciclo já tem
 * revisão ou contexto) e entrega ao painel. Sem nada do que mostrar, não ocupa lugar.
 */
export function DeliveryResult({
  client,
  projectId,
  task,
  stages,
  title,
  end = null,
  endActions
}: DeliveryResultProps) {
  const reviewId = reviewIdOf(task);
  const contextId = contextDeliveryIdOf(task);
  const loadEvaluation = useCallback(
    () => (reviewId ? readDeliveryEvaluation(client, projectId, reviewId) : Promise.resolve(null)),
    [client, projectId, reviewId]
  );
  const loadContext = useCallback(
    () => (contextId ? readContextDelivery(client, projectId, contextId) : Promise.resolve(null)),
    [client, projectId, contextId]
  );
  const evaluation = useAsyncResource<DeliveryEvaluation | null>(loadEvaluation);
  const context = useAsyncResource<ContextDelivery | null>(loadContext);

  const evaluationReading = useMemo(() => reading(reviewId, evaluation), [reviewId, evaluation]);
  const model = useMemo(
    () =>
      deriveDeliveryResult({
        task,
        stages,
        title,
        evaluation: evaluationReading,
        context: reading(contextId, context)
      }),
    [task, stages, title, contextId, evaluationReading, context]
  );
  // O dado chegou quando a avaliação deixa de carregar e vem pronta; sem revisão não há o que esperar, então nada anima.
  const evaluated = evaluationReading.state === 'ready';
  return model.visible || end ? (
    <DeliveryResultView model={model} evaluated={evaluated} end={end} endActions={endActions} />
  ) : null;
}

/**
 * O painel já com tudo derivado: só desenha. `evaluated` diz se a avaliação do motor já chegou: quando passa de falso a
 * verdadeiro com o painel aberto, as leituras que dependem dela entram; painel que já nasce com ela não anima.
 */
export function DeliveryResultView({
  model,
  evaluated = true,
  end = null,
  endActions
}: {
  model: DeliveryResultModel;
  evaluated?: boolean;
  end?: DeliveryEnd | null;
  endActions?: ReactNode;
}) {
  const titleId = useId();
  const scope = useRef<HTMLDivElement>(null);
  useResultReveal(scope, evaluated, reveal);
  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.panel}>
      <div ref={scope} className={styles.reveal}>
        <h3 id={titleId} className={styles.title}>
          {end ? 'Fim da entrega' : 'Resultado da tarefa'}
        </h3>
        {end ? (
          <div className={styles.end}>
            <p className={styles.endState} role="status">
              <StatusChip tone={END_TONE[end.phase]}>{end.label}</StatusChip> {end.statement}
            </p>
            <p className={styles.endNext}>
              <strong>Próxima ação:</strong> {end.next}
            </p>
          </div>
        ) : null}
        <dl className={styles.summary}>
          <div>
            <dt>Pedido</dt>
            <dd>{model.summary.request}</dd>
          </div>
          <div>
            <dt>O que foi feito</dt>
            <dd>{model.summary.done}</dd>
          </div>
          <div>
            <dt>Resultado</dt>
            <dd>{model.summary.outcome}</dd>
          </div>
        </dl>
        <InlineNotice tone="info" title="Cada leitura é separada">
          Não existe nota única de qualidade. Cada indicador diz de onde veio (visto pelo Spock, declarado pelo agente,
          não executado ou não se aplica) e, na dica ao passar o mouse ou focar, o que ele não prova.
        </InlineNotice>
        <div className={styles.grid}>
          {model.sections.map((section) => (
            <DeliveryResultSection key={section.id} section={section} />
          ))}
        </div>
        {end?.canAct ? endActions : null}
      </div>
    </SurfaceCard>
  );
}
