import { summarizeTask } from '@/features/pipeline-task/domain/task-summary';
import { Disclosure, MetricGrid, MetricItem } from '@/shared/components';
import type { PipelineTask } from '@/shared/schema/pipeline';

import { countCycleStages } from '../domain/cycle-glance';
import { STAGE_STATE_LABEL } from '../domain/labels';
import type { CycleStage } from '../domain/cycle-stages';
import { currentStage } from '../domain/cycle-stages';
import styles from './engineering-cycle.module.scss';

/** Numeros reais do detalhe do ciclo: etapas, passos do pipeline e etapa atual, sem inventar saude. */
export function CycleDetailGlance({ stages, task }: { stages: readonly CycleStage[]; task: PipelineTask | null }) {
  const counts = countCycleStages(stages);
  const current = currentStage(stages);
  const pipeline = task ? summarizeTask(task) : null;

  return (
    <div className={styles.glance}>
      <MetricGrid aria-label="Resumo do ciclo da tarefa" density="compact">
        <MetricItem label="Etapas concluídas" value={counts.done} hint={`de ${stages.length}`} />
        <MetricItem
          label="Pedem atenção"
          value={counts.attention}
          tone={counts.attention > 0 ? 'warning' : 'neutral'}
          hint="Em andamento, bloqueadas ou com falha"
        />
        <MetricItem
          label="Passos do pipeline"
          value={pipeline ? `${pipeline.done}/${pipeline.total}` : 'Sem dados'}
          hint={
            pipeline
              ? pipeline.pending > 0
                ? `${pipeline.pending} ainda nao concluidos`
                : 'Todos os aplicaveis concluidos ou dispensados'
              : 'Sem tarefa no ciclo'
          }
        />
        <MetricItem
          label="Etapa atual"
          value={current ? current.title : 'Nenhuma'}
          hint={current ? STAGE_STATE_LABEL[current.state] : 'Concluidas ou dispensadas'}
        />
      </MetricGrid>
      <Disclosure summary="Como ler este resumo" className={styles.method}>
        <dl className={styles.readings}>
          <div>
            <dt>Etapas concluídas</dt>
            <dd>
              Quantas das sete etapas o motor marcou como concluidas. &quot;Sem dado&quot; e dispensada nao entram aqui.
            </dd>
          </div>
          <div>
            <dt>Pedem atenção</dt>
            <dd>Etapas em andamento, bloqueadas ou com falha. Pendente puro nao conta como atencao.</dd>
          </div>
          <div>
            <dt>Passos do pipeline</dt>
            <dd>
              Passos aplicaveis da tarefa (done / total). Dispensados nao entram no total. Fonte distinta das sete
              etapas de negocio.
            </dd>
          </div>
          <div>
            <dt>Etapa atual</dt>
            <dd>A primeira etapa que ainda pede algo. Nenhuma significa que todas estao concluidas ou dispensadas.</dd>
          </div>
        </dl>
      </Disclosure>
    </div>
  );
}
