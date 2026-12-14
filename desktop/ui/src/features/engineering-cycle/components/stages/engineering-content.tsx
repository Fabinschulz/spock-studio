import { InlineNotice } from '@/shared/components/ui';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import styles from '../engineering-cycle.module.scss';
import { StepRows } from '../step-rows';
import type { StageContentProps } from './types';

export function EngineeringContent({ snapshot, stage }: StageContentProps) {
  const { task } = snapshot.result;
  return (
    <>
      <section className={styles.section} aria-label="Passos da engenharia">
        <h3 className={styles.subtitle}>Passos</h3>
        <StepRows steps={stage.steps} label="Passos da engenharia" />
        <InlineNotice tone="info">
          “Visto pelo Spock” é o que ele leu do próprio registro. “Declarado” é o que o agente afirmou: o Spock não viu
          a edição nem os testes. Um passo concluído só com artefato declarado não prova que o trabalho aconteceu.
        </InlineNotice>
      </section>
      <section className={styles.section} aria-label="Ambiente da tarefa">
        <h3 className={styles.subtitle}>Ambiente</h3>
        <ul className={styles.plain}>
          <li>Branch: {task.branch ? <code>{task.branch}</code> : 'ainda não ligada à tarefa'}</li>
          <li>Worktree: {task.worktreePath ? <code>{task.worktreePath}</code> : 'ainda não ligada à tarefa'}</li>
        </ul>
        <p className={styles.muted}>
          Para preparar a worktree e levar a tarefa ao agente, abra a execução do pedido em{' '}
          <Button type="button" variant="text" size="small" href={pathTo('runs')}>
            Execuções
          </Button>
          . Esta tela só lê.
        </p>
      </section>
    </>
  );
}
