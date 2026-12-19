import { DeliveryDecisionPanel } from '@/features/delivery-decision';
import { PipelineTaskSummary, type usePipelineTask } from '@/features/pipeline-task';
import { CreatePullRequestAction } from '@/features/pr-actions';
import { PullRequestPanel } from '@/features/pull-request';
import type { EngineClient } from '@/shared/api';
import { ErrorState } from '@/shared/components/ui';
import { cyclePath } from '@/shared/routing';
import type { ProjectTaskDelivery, TaskPullRequest } from '@/shared/schema';
import { Link } from 'react-router';

import { returnToExecution } from '../../domain/execution-return';
import styles from './delivery-outcome.module.scss';
import { ProofSeal } from './proof-seal';

interface DeliveryOutcomeProps {
  client: EngineClient;
  projectId: string;
  runId: string;
  branch: string;
  taskKey: string | null;
  taskId: string | null;
  handedOff: boolean;
  delivery: ProjectTaskDelivery | null;
  /** O PR que o Spock já sincronizou. */
  pullRequest: TaskPullRequest | null;
  /** O motor achou um PR pela branch (ou o agente informou um), ainda sem o Spock o ter sincronizado. */
  hasAgentPullRequest: boolean;
  pullRequestOpen: boolean;
  onClosePullRequest: () => void;
  searchFailed: boolean;
  onSearch: () => Promise<void>;
  pullRequestBase: string | undefined;
  cycle: ReturnType<typeof usePipelineTask>;
}

/** Onde a entrega está: o PR (ou por que ele não apareceu), o ciclo da tarefa e a decisão de quem aprova. */
export function DeliveryOutcome({
  client,
  projectId,
  runId,
  branch,
  taskKey,
  taskId,
  handedOff,
  delivery,
  pullRequest,
  hasAgentPullRequest,
  pullRequestOpen,
  onClosePullRequest,
  searchFailed,
  onSearch,
  pullRequestBase,
  cycle
}: DeliveryOutcomeProps) {
  return (
    <>
      {pullRequestOpen && pullRequest ? (
        <PullRequestPanel
          client={client}
          projectId={projectId}
          number={String(pullRequest.number)}
          taskKey={taskKey}
          branch={branch}
          taskId={taskId}
          writable
          onClose={onClosePullRequest}
        />
      ) : null}
      {handedOff && !pullRequest && !hasAgentPullRequest ? (
        <CreatePullRequestAction
          client={client}
          projectId={projectId}
          taskId={taskId}
          head={branch}
          base={pullRequestBase}
          onDone={() => void onSearch()}
        />
      ) : null}
      {handedOff && delivery && !pullRequest && delivery.limitations.length > 0 ? (
        <ul className={styles.deliveryNote} aria-label="Por que o PR não apareceu">
          {delivery.limitations.map((limitation) => (
            <li key={limitation}>{limitation}</li>
          ))}
        </ul>
      ) : null}
      {searchFailed ? (
        <ErrorState onRetry={() => void onSearch()}>
          Não consegui procurar o PR agora. O que o Spock já tinha guardado continua valendo.
        </ErrorState>
      ) : null}
      <ProofSeal pullRequest={pullRequest} />
      <PipelineTaskSummary state={cycle.state} refreshing={cycle.refreshing} onRefresh={() => void cycle.refresh()} />
      {taskKey && cycle.state.status === 'ready' ? (
        <p>
          <Link to={cyclePath(taskKey)} state={returnToExecution(runId)}>
            Ver o ciclo completo desta tarefa
          </Link>
        </p>
      ) : null}
      <DeliveryDecisionPanel client={client} projectId={projectId} taskKey={handedOff ? taskKey : null} />
    </>
  );
}
