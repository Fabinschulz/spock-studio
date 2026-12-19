import { toolsAskForMine, type BootApi } from '@/features/boot';
import type { UseConversation } from '@/features/conversation-state';
import { ConversationTurnDetails, unchangedReads, type ConversationTurnState } from '@/features/conversation-turn';
import type { CycleTarget } from '@/features/engineering-cycle';
import type { EngineClient } from '@/shared/api';
import { Disclosure } from '@/shared/components';
import type { UndoNotice } from '@/shared/hooks';
import type { OpenWorkItem, WorkspaceSessionMessage } from '@/shared/schema';
import { BlockersOffer } from '@/features/work-blockers';

import styles from '../../home-page.module.scss';
import { earlierReads, lastTurnAnswerId } from '../../domain/earlier-reads';
import { TaskListOffer } from './task-list-offer';

interface TurnOutcomeProps {
  client: EngineClient;
  state: Extract<ConversationTurnState, { status: 'answered' }>;
  bootApi: BootApi | null;
  projectId: string | null;
  conversation: UseConversation;
  messages: readonly WorkspaceSessionMessage[];
  onPickTask: (item: OpenWorkItem) => void;
  onFollowCycle: (targets: readonly CycleTarget[]) => void;
  onRemoved: (notice: UndoNotice) => void;
}

/**
 * A resposta do turno já está na conversa (o motor gravou); aqui fica só o que a explica, e a lista de tarefas quando o modelo
 * as leu: o quadro sincroniza as fontes, que o turno sozinho não pode fazer.
 */
export function TurnOutcome({
  client,
  state,
  bootApi,
  projectId,
  conversation,
  messages,
  onPickTask,
  onFollowCycle,
  onRemoved
}: TurnOutcomeProps) {
  const readTasks = state.turn.tools.some(
    (tool) => tool.capabilityId === 'management.open_items' && tool.status === 'completed'
  );
  // O modelo investigou os bloqueantes: a matriz com a evidência de cada item vem do motor, não do texto do modelo.
  const readBlockers = state.turn.tools.some(
    (tool) => tool.capabilityId === 'engineering.blockers' && tool.status === 'completed'
  );
  return (
    <div className={styles.bootOutcome}>
      {projectId && readBlockers ? <BlockersOffer key={projectId} client={client} projectId={projectId} /> : null}
      {bootApi && projectId && readTasks ? (
        <TaskListOffer
          client={client}
          api={bootApi}
          projectId={projectId}
          conversation={conversation}
          initialMine={toolsAskForMine(state.turn.tools)}
          onPick={onPickTask}
          onFollowCycle={onFollowCycle}
          onRemoved={onRemoved}
        />
      ) : null}
      <Disclosure summary="Ver como o Spock chegou nisso">
        <ConversationTurnDetails
          turn={state.turn}
          unchanged={unchangedReads(earlierReads(messages, lastTurnAnswerId(messages)), state.turn.tools)}
        />
      </Disclosure>
    </div>
  );
}
