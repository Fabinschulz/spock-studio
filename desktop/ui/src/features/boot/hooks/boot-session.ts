import type { BootRecord, TaskBrief } from '@/shared/schema';
import type { BootProgress } from '../domain/boot-progress';
import { createValueStore, type ValueStore } from '@/shared/utils';

export type BootState =
  | { status: 'idle' }
  /** `text`: o que a pessoa pediu, quando o pedido nasce de uma mensagem dela; a conversa o mostra enquanto o motor trabalha. */
  | { status: 'running'; label: string; progress: BootProgress; text?: string; progressId?: string }
  | { status: 'ready'; record: BootRecord; text: string; brief: TaskBrief | null }
  | { status: 'failed'; message: string };

/**
 * O estado de um pedido ao Boot fora da tela que o mostra. Quem o guarda acima das rotas faz o pedido em andamento
 * terminar e o resultado continuar à vista mesmo que a pessoa saia da Home e volte.
 */
export interface BootSession extends ValueStore<BootState> {
  /** Reserva a vez de rodar; falso quando já há um pedido em andamento (um duplo Enter chega antes de o estado mudar). */
  begin: () => boolean;
  end: () => void;
  isRunning: () => boolean;
}

export function createBootSession(): BootSession {
  const store = createValueStore<BootState>({ status: 'idle' });
  let inFlight = false;
  return {
    ...store,
    begin: () => {
      if (inFlight) return false;
      inFlight = true;
      return true;
    },
    end: () => {
      inFlight = false;
    },
    isRunning: () => inFlight
  };
}

/**
 * Onde cada pedido guarda o seu estado. O resultado cai na sessão do projeto a que o pedido pertence, e não na do projeto
 * que estiver aberto quando ele terminar: escolher a pasta no meio do pedido não pode fazer o resultado sumir.
 */
export interface BootSessions {
  /** A do projeto aberto agora: é o que a Home mostra. */
  current: BootSession;
  of: (projectId: string | undefined) => BootSession;
}
