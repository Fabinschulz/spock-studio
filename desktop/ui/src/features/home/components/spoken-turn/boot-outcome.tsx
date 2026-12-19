import {
  BootContextPanel,
  BootResultCard,
  asksForMine,
  offersOpenItems,
  type BootApi,
  type BootState
} from '@/features/boot';
import type { UseConversation } from '@/features/conversation-state';
import type { CycleTarget } from '@/features/engineering-cycle';
import type { useWorkspaceSession } from '@/features/workspace-session';
import type { EngineClient } from '@/shared/api';
import { Disclosure } from '@/shared/components';
import type { UndoNotice } from '@/shared/hooks';
import type { OpenWorkItem } from '@/shared/schema';
import { BlockersOffer } from '@/features/work-blockers';

import styles from '../../home-page.module.scss';
import { TaskListOffer } from './task-list-offer';
import { useOpenResultRoute } from '../../hooks/use-open-result-route';

interface BootOutcomeProps {
  client: EngineClient;
  state: Extract<BootState, { status: 'ready' }>;
  bootApi: BootApi | null;
  projectId: string | null;
  conversation: UseConversation;
  session: ReturnType<typeof useWorkspaceSession>;
  alreadySaid: ReadonlySet<string>;
  /** O ambiente ainda não foi preparado: o resultado oferece preparar e continuar. */
  environmentPending: boolean;
  onPrepareEnvironment: () => void;
  onChoose: (capabilityId: string) => void;
  onDismiss: () => void;
  onPickTask: (item: OpenWorkItem, bootId?: string) => void;
  onFollowCycle: (targets: readonly CycleTarget[]) => void;
  onRemoved: (notice: UndoNotice) => void;
}

/** O resultado do Boot: o cartão com o que o Spock entendeu e o próximo passo, e como ele chegou nisso, recolhido. */
export function BootOutcome({
  client,
  state,
  bootApi,
  projectId,
  conversation,
  session,
  alreadySaid,
  environmentPending,
  onPrepareEnvironment,
  onChoose,
  onDismiss,
  onPickTask,
  onFollowCycle,
  onRemoved
}: BootOutcomeProps) {
  const openRoute = useOpenResultRoute(session);
  return (
    <div className={styles.bootOutcome}>
      <BootResultCard
        record={state.record}
        brief={state.brief}
        onOpen={(route) => openRoute(state, route)}
        onPrepareEnvironment={environmentPending ? onPrepareEnvironment : undefined}
        onChoose={onChoose}
        onDismiss={onDismiss}
        alreadySaid={alreadySaid}
      >
        {projectId &&
        state.record.intent?.capabilityId === 'engineering.blockers' &&
        state.record.result?.outcome === 'answered' ? (
          <BlockersOffer key={projectId} client={client} projectId={projectId} />
        ) : null}
        {bootApi && projectId && offersOpenItems(state.record) ? (
          <TaskListOffer
            client={client}
            api={bootApi}
            projectId={projectId}
            conversation={conversation}
            initialMine={asksForMine(state.record)}
            withAttachments
            onPick={(item) => onPickTask(item, state.record.id)}
            onFollowCycle={onFollowCycle}
            onRemoved={onRemoved}
          />
        ) : null}
      </BootResultCard>
      {state.record.result ? (
        <Disclosure summary="Ver como o Spock chegou nisso">
          <BootContextPanel result={state.record.result} brief={state.brief} />
        </Disclosure>
      ) : null}
    </div>
  );
}
