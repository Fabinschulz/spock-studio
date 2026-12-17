import { CycleFollow } from '@/features/engineering-cycle';
import { TaskRequestCard, type StartedRequest } from '@/features/engineering-request';
import type { EngineClient } from '@/shared/api';

import type { HomeCycle } from './use-home-cycle';

interface ConversationCycleProps {
  client: EngineClient;
  projectId: string;
  cycle: HomeCycle;
  onStarted: (started: StartedRequest) => void;
  onOpenFullForm: (goal: string, taskType: string | undefined, bootId: string | undefined) => void;
}

/** O pedido da tarefa escolhida e o ciclo que a pessoa acompanha, no fim da conversa. */
export function ConversationCycle({ client, projectId, cycle, onStarted, onOpenFullForm }: ConversationCycleProps) {
  const { taskRequest, followed } = cycle;
  return (
    <>
      {taskRequest ? (
        <TaskRequestCard
          key={taskRequest.goal}
          client={client}
          projectId={projectId}
          draft={taskRequest}
          onStarted={onStarted}
          onClose={cycle.closeRequest}
          onOpenFullForm={(goal) => onOpenFullForm(goal, taskRequest.taskType, taskRequest.bootId)}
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
