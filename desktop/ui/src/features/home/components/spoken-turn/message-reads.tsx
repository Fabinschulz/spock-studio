import { ConversationReads, unchangedReads } from '@/features/conversation-turn';
import { Disclosure } from '@/shared/components';
import type { WorkspaceSessionMessage } from '@/shared/schema';

import { earlierReads } from '../../domain/earlier-reads';

interface MessageReadsProps {
  message: WorkspaceSessionMessage;
  messages: readonly WorkspaceSessionMessage[];
  /** A resposta que o turno de agora já explica no fim da conversa: repetir seria mostrar a mesma lista duas vezes. */
  explainedAnswerId: string | undefined;
}

/** De onde veio cada resposta que a conversa guardou, recolhido. */
export function MessageReads({ message, messages, explainedAnswerId }: MessageReadsProps) {
  if (message.id === explainedAnswerId) return null;
  return (
    <Disclosure summary="Ver como o Spock chegou nisso">
      <ConversationReads
        tools={message.tools}
        unchanged={unchangedReads(earlierReads(messages, message.id), message.tools)}
      />
    </Disclosure>
  );
}
