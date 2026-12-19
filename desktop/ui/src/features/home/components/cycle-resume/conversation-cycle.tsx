import { CycleFollow } from '@/features/engineering-cycle';
import { TaskRequestCard, type StartedRequest } from '@/features/engineering-request';
import type { EngineClient } from '@/shared/api';
import { executionPath, handoffState, pathTo } from '@/shared/routing';
import { useNavigate } from 'react-router';

import type { HomeCycle } from '../../hooks/use-home-cycle';

interface ConversationCycleProps {
  client: EngineClient;
  projectId: string;
  cycle: HomeCycle;
}

/** O pedido da tarefa escolhida e o ciclo que a pessoa acompanha, no fim da conversa. */
export function ConversationCycle({ client, projectId, cycle }: ConversationCycleProps) {
  const navigate = useNavigate();
  const { taskRequest, followed } = cycle;

  // Iniciar leva ao ciclo da tarefa, sem sair da conversa; sem ciclo para acompanhar, vai à tela da execução.
  const started = ({ runId, cycleKey }: StartedRequest) => {
    cycle.closeRequest();
    if (cycleKey) cycle.follow([{ key: cycleKey, blockedBy: null }], runId);
    else navigate(executionPath(runId));
  };

  return (
    <>
      {taskRequest ? (
        <TaskRequestCard
          key={taskRequest.goal}
          client={client}
          projectId={projectId}
          draft={taskRequest}
          onStarted={started}
          onClose={cycle.closeRequest}
          onOpenFullForm={(goal) =>
            navigate(pathTo('engineeringRequest'), {
              state: handoffState(goal, taskRequest.taskType, taskRequest.bootId)
            })
          }
        />
      ) : null}
      {followed ? (
        <CycleFollow
          key={projectId}
          client={client}
          projectId={projectId}
          followed={followed}
          onShow={cycle.showTask}
          onClose={cycle.closeFollow}
        />
      ) : null}
    </>
  );
}
