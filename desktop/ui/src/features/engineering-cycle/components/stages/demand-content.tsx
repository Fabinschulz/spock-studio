import { PreflightCard } from '@/features/preflight';
import type { PreflightPurpose, PreflightTarget } from '@/shared/schema';
import { cyclePath, pathTo, returnState } from '@/shared/routing';
import { useNavigate } from 'react-router';

import styles from '../engineering-cycle.module.scss';
import { StepRows } from '../step-rows';
import type { StageContentProps } from './types';

const PURPOSES: readonly PreflightPurpose[] = ['read_tasks', 'implement', 'deliver_pr'];
const FIX_PATH: Record<PreflightTarget, string> = {
  connections: pathTo('connections'),
  agents: pathTo('agentsIde'),
  models: pathTo('connectionsModels'),
  harness: pathTo('projectHarness')
};

export function DemandContent({ client, projectId, snapshot, stage }: StageContentProps) {
  const navigate = useNavigate();
  const { task } = snapshot.result;
  return (
    <>
      <section className={styles.section} aria-label="Passos da demanda">
        <h3 className={styles.subtitle}>Passos</h3>
        <StepRows steps={stage.steps} label="Passos da demanda" />
        <p className={styles.muted}>
          O ciclo guarda só o retrato do ticket (quantos comentários, anexos e subtarefas e um hash), nunca o texto.
          Anexos ainda não são interpretados.
        </p>
      </section>
      <PreflightCard
        client={client}
        projectId={projectId}
        purposes={PURPOSES}
        taskKey={task.key}
        onProceedChange={() => undefined}
        onFix={(target) =>
          navigate(FIX_PATH[target], {
            state: returnState({ to: 'cycle', label: 'o ciclo da tarefa', path: cyclePath(task.key) })
          })
        }
      />
    </>
  );
}
