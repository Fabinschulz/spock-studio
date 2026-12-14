import { PullRequestPanel } from '@/features/pull-request';
import { openExternalLink } from '@/shared/api';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import { ApprovalsNote } from '../approvals-note';
import styles from '../engineering-cycle.module.scss';
import { StepRows } from '../step-rows';
import type { StageContentProps } from './types';

export function PullRequestContent({ client, projectId, snapshot, stage }: StageContentProps) {
  const { task } = snapshot.result;
  const pullRequest = task.pullRequest;
  return (
    <>
      <section className={styles.section} aria-label="Passo do pull request">
        <h3 className={styles.subtitle}>Passo</h3>
        <StepRows steps={stage.steps} label="Passo do pull request" />
      </section>
      <ApprovalsNote />
      {pullRequest ? (
        <>
          {pullRequest.url ? (
            <div className={styles.actions}>
              <Button variant="outlined" size="small" onClick={() => void openExternalLink(pullRequest.url!)}>
                Abrir o PR no provedor
              </Button>
            </div>
          ) : null}
          <PullRequestPanel
            client={client}
            projectId={projectId}
            number={String(pullRequest.number)}
            taskKey={task.key}
            branch={task.branch}
          />
        </>
      ) : (
        <p className={styles.muted}>
          Nenhum pull request está ligado a esta tarefa. O Spock o procura quando a tarefa é levada ao agente, na
          execução do pedido (
          <Button type="button" variant="text" size="small" href={pathTo('runs')}>
            Execuções
          </Button>
          ). O Spock não abre PR.
        </p>
      )}
    </>
  );
}
