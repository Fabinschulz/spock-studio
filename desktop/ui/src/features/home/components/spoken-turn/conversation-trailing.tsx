import { BootProgressList, type BootState } from '@/features/boot';
import { ConversationTurnProgress, type ConversationTurnState } from '@/features/conversation-turn';
import { InlineNotice } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import { BootOutcome } from './boot-outcome';
import type { TrailingKind } from '../../domain/spoken-trailing';
import { TurnOutcome } from './turn-outcome';

type OutcomeProps = Omit<Parameters<typeof BootOutcome>[0], 'state'> &
  Pick<Parameters<typeof TurnOutcome>[0], 'messages'>;

interface ConversationTrailingProps extends OutcomeProps {
  kind: TrailingKind;
  turn: ConversationTurnState;
  boot: BootState;
}

/**
 * A vez atual do Spock no fim da conversa: o andamento, o aviso de que parou ou falhou, e o desfecho do Boot ou do turno. É a
 * única peça que olha para os dois estados; quem a monta só diz qual deles vale (`kind`).
 */
export function ConversationTrailing({ kind, turn, boot, messages, ...outcome }: ConversationTrailingProps) {
  const { client, bootApi, projectId, conversation, onPickTask, onFollowCycle, onRemoved } = outcome;
  switch (kind) {
    case 'turn-progress':
      return turn.status === 'running' ? (
        <ConversationTurnProgress stage={turn.stage} tools={turn.tools} preview={turn.preview} />
      ) : null;
    case 'turn-stopped':
      return (
        <InlineNotice tone="info">
          Você parou o pedido antes da resposta. Nada dele ficou guardado na conversa.
        </InlineNotice>
      );
    case 'boot-progress':
      return boot.status === 'running' ? <BootProgressList label={boot.label} progress={boot.progress} /> : null;
    case 'boot-failed':
      return boot.status === 'failed' ? (
        <InlineNotice tone="danger">
          <p>{boot.message}</p>
          <p>
            Tente de novo; se continuar, veja o{' '}
            <Button type="button" variant="text" size="small" href={pathTo('settingsDiagnostics')}>
              Diagnóstico
            </Button>
            .
          </p>
        </InlineNotice>
      ) : null;
    case 'boot-result':
      return boot.status === 'ready' ? (
        <>
          {turn.status === 'fell-back' ? (
            <InlineNotice tone="info">
              O modelo não respondeu{turn.errorCode ? ` (${turn.errorCode})` : ''}; respondi sem ele, pelo Spock.
            </InlineNotice>
          ) : null}
          <BootOutcome state={boot} {...outcome} />
        </>
      ) : null;
    case 'turn-result':
      return turn.status === 'answered' ? (
        <TurnOutcome
          state={turn}
          messages={messages}
          client={client}
          bootApi={bootApi}
          projectId={projectId}
          conversation={conversation}
          onPickTask={onPickTask}
          onFollowCycle={onFollowCycle}
          onRemoved={onRemoved}
        />
      ) : null;
    case 'none':
      return null;
  }
}
