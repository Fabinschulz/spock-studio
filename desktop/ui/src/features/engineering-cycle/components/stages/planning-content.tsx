import { CLASSIFICATION_LABEL, CLASSIFICATION_TONE } from '@/features/task-planning';
import { taskKindLabel, taskRiskLabel } from '@/features/timeline';
import { ResourceView, StatusChip } from '@/shared/components/ui';
import { useAsyncResource } from '@/shared/hooks';
import type { PlanVersion } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { useCallback } from 'react';

import { readPlan } from '../../service/cycle-api';
import styles from '../engineering-cycle.module.scss';
import { StepRows } from '../step-rows';
import type { StageContentProps } from './types';

const BASIS_TEXT = {
  declared: 'declarada',
  derived: 'derivada do pedido',
  default: 'padrão (nada a derivar)'
} as const;
const PLAN_STATUS = { proposed: 'proposta', approved: 'aprovada', superseded: 'substituída' } as const;

export function PlanningContent({ client, projectId, snapshot, stage }: StageContentProps) {
  const { task } = snapshot.result;
  const { classification, plan } = task;
  return (
    <>
      <section className={styles.section} aria-label="Classificação da tarefa">
        <h3 className={styles.subtitle}>Classificação</h3>
        <p className={styles.line}>
          Tipo: {taskKindLabel(classification.kind)} · risco {taskRiskLabel(classification.risk)}. Base:{' '}
          {BASIS_TEXT[classification.basis]}.
        </p>
        <h3 className={styles.subtitle}>Passos</h3>
        <StepRows steps={stage.steps} label="Passos do planejamento" />
      </section>
      <section className={styles.section} aria-label="Plano de várias tarefas">
        <h3 className={styles.subtitle}>Plano de várias tarefas</h3>
        {plan ? (
          <PlanDetail
            client={client}
            projectId={projectId}
            planId={plan.planId}
            version={plan.version}
            taskKeys={task.keys}
          />
        ) : (
          <p className={styles.muted}>
            Esta tarefa não está ligada a um plano de várias tarefas (foi aberta sozinha). Sem plano, não há fases nem
            paralelismo a mostrar.
          </p>
        )}
      </section>
    </>
  );
}

function PlanDetail({
  client,
  projectId,
  planId,
  version,
  taskKeys
}: {
  client: StageContentProps['client'];
  projectId: string;
  planId: string;
  version: number;
  taskKeys: readonly string[];
}) {
  const load = useCallback(() => readPlan(client, projectId, planId, version), [client, projectId, planId, version]);
  const resource = useAsyncResource(load);
  return (
    <ResourceView resource={resource} loading="Lendo o plano…" fallbackError="Não consegui ler o plano agora.">
      {(plan) => <PlanBody plan={plan} taskKeys={taskKeys} />}
    </ResourceView>
  );
}

function PlanBody({ plan, taskKeys }: { plan: PlanVersion; taskKeys: readonly string[] }) {
  const item = plan.content.items.find((candidate) => taskKeys.includes(candidate.key));
  const approved = plan.status === 'approved';
  return (
    <>
      <p className={styles.line}>
        Versão {plan.version}, {PLAN_STATUS[plan.status]}
        {plan.approvedAt ? ` em ${formatEngineDate(plan.approvedAt)}` : ''}. Hash {plan.contentHash.slice(0, 12)}.
        {!approved ? ' Só a versão aprovada abre tarefas no ciclo.' : ''}
      </p>
      {item ? (
        <ul className={styles.plain} aria-label="Esta tarefa no plano">
          <li className={styles.row}>
            <StatusChip tone={CLASSIFICATION_TONE[item.classification]}>
              {CLASSIFICATION_LABEL[item.classification]}
            </StatusChip>
            <span className={styles.rowName}>{item.reason}</span>
          </li>
          <li>Depende de: {item.dependsOn.length > 0 ? item.dependsOn.join(', ') : 'nenhuma tarefa'}.</li>
          {item.conflictsWith.length > 0 ? <li>Conflita com: {item.conflictsWith.join(', ')}.</li> : null}
          {item.blockers.map((blocker) => (
            <li key={`${blocker.kind}:${blocker.reason}`}>Bloqueio: {blocker.reason}</li>
          ))}
          <li>
            Paralelismo: {item.parallel.allowed ? 'permitido' : 'não permitido'}. {item.parallel.reason}
          </li>
        </ul>
      ) : (
        <p className={styles.muted}>A versão do plano não lista esta tarefa.</p>
      )}
      <h3 className={styles.subtitle}>Fases</h3>
      <ol className={styles.list} aria-label="Fases do plano">
        {plan.content.phases.map((phase) => (
          <li key={phase.index}>
            {phase.title}: {phase.items.join(', ')}
            {phase.items.some((key) => taskKeys.includes(key)) ? ' (inclui esta tarefa)' : ''}
          </li>
        ))}
      </ol>
      {plan.content.limitations.length > 0 ? (
        <ul className={styles.list} aria-label="Limites do plano">
          {plan.content.limitations.map((text) => (
            <li key={text}>{text}</li>
          ))}
        </ul>
      ) : null}
    </>
  );
}
