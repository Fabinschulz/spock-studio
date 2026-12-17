import type { EngineClient } from '@/shared/api';
import { InlineNotice, SurfaceCard } from '@/shared/components/ui';
import { useAsyncResource, type Resource } from '@/shared/hooks';
import type { ContextDelivery, DeliveryEvaluation } from '@/shared/schema';
import type { PipelineTask } from '@/shared/schema/pipeline';
import { useCallback, useId, useMemo } from 'react';

import type { CycleStage } from '../domain/cycle-stages';
import { contextDeliveryIdOf, deriveDeliveryResult, reviewIdOf } from '../domain/delivery-result';
import type { DeliveryResultModel, Reading } from '../domain/delivery-result-types';
import { readContextDelivery, readDeliveryEvaluation } from '../service/cycle-api';
import { DeliveryResultSection } from './delivery-result-section';
import styles from './delivery-result.module.scss';

interface DeliveryResultProps {
  client: EngineClient;
  projectId: string;
  task: PipelineTask;
  stages: readonly CycleStage[];
  title?: string | null;
}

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
export function DeliveryResult({ client, projectId, task, stages, title }: DeliveryResultProps) {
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

  const model = useMemo(
    () =>
      deriveDeliveryResult({
        task,
        stages,
        title,
        evaluation: reading(reviewId, evaluation),
        context: reading(contextId, context)
      }),
    [task, stages, title, reviewId, contextId, evaluation, context]
  );
  return model.visible ? <DeliveryResultView model={model} /> : null;
}

/** O painel já com tudo derivado: só desenha. */
export function DeliveryResultView({ model }: { model: DeliveryResultModel }) {
  const titleId = useId();
  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.panel}>
      <h3 id={titleId} className={styles.title}>
        Resultado da tarefa
      </h3>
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
    </SurfaceCard>
  );
}
