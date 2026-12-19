import { AttachmentInsightsPanel } from '@/features/attachment-insights';
import { OpenItemsPicker, type BootApi } from '@/features/boot';
import type { UseConversation } from '@/features/conversation-state';
import type { CycleTarget } from '@/features/engineering-cycle';
import type { EngineClient } from '@/shared/api';
import type { UndoNotice } from '@/shared/hooks';
import type { OpenWorkItem } from '@/shared/schema';

interface TaskListOfferProps {
  client: EngineClient;
  api: BootApi;
  projectId: string;
  conversation: UseConversation;
  initialMine: boolean;
  /** A prévia da tarefa também lê os anexos dela; só o resultado do Boot tem esse painel. */
  withAttachments?: boolean;
  onPick: (item: OpenWorkItem) => void;
  onFollowCycle: (targets: readonly CycleTarget[]) => void;
  onRemoved: (notice: UndoNotice) => void;
}

/** A lista de tarefas abertas dentro da vez do Spock, com a seleção e a visão guardadas na conversa. */
export function TaskListOffer({
  client,
  api,
  projectId,
  conversation,
  initialMine,
  withAttachments = false,
  onPick,
  onFollowCycle,
  onRemoved
}: TaskListOfferProps) {
  return (
    <OpenItemsPicker
      key={projectId}
      api={api}
      projectId={projectId}
      onPick={onPick}
      onRemoved={onRemoved}
      onFollowCycle={onFollowCycle}
      selectionMemory={conversation.selection}
      viewMemory={conversation.taskView}
      initialMine={initialMine}
      {...(withAttachments
        ? {
            renderPreviewExtras: (item: OpenWorkItem) => (
              <AttachmentInsightsPanel client={client} projectId={projectId} taskKey={item.key} source={item.source} />
            )
          }
        : {})}
    />
  );
}
