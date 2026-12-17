import type { ComposerRequest } from '@/features/ask';
import type { AskKind } from '@/features/ask';
import type { useBoot } from '@/features/boot';
import { awaitingFromRecord, type AwaitingRequest, type UseConversation } from '@/features/conversation-state';
import type { useConversationTurn } from '@/features/conversation-turn';
import type { useWorkspaceSession } from '@/features/workspace-session';
import { DEFAULT_SESSION_ID, type BootRecord } from '@/shared/schema';
import { useRef } from 'react';

type BootHandle = ReturnType<typeof useBoot>;
type TurnHandle = ReturnType<typeof useConversationTurn>;
type SessionHandle = ReturnType<typeof useWorkspaceSession>;

// O tipo de atividade que a pessoa marcou de propósito vira a capacidade do Spock direto, sem interpretar o texto.
const CAPABILITY_BY_KIND: Record<AskKind, string> = {
  request: 'engineering.request',
  agent: 'engineering.code_question',
  assistant: 'management.assistant',
  idea: 'ideas.idea_to_project'
};

interface RequestFlowOptions {
  /** O projeto aberto; a conversa e as esperas do pedido pertencem a ele. */
  projectId: string | null;
  sessionId: string;
  boot: BootHandle;
  turn: TurnHandle;
  conversation: UseConversation;
  session: SessionHandle;
  /** O motor diz se há modelo conectado; `null` enquanto não respondeu. */
  modelConfigured: boolean | null;
  onRecovered: (bootId: string, recoveredId: string) => void;
}

/**
 * Todos os caminhos de um pedido na Home: texto livre vira turno de conversa ou Boot, a retomada de um Boot, a escolha de uma
 * alternativa, a consulta direta e a volta de um pedido que esperava uma conexão. Um pedido por vez, seja turno ou Boot: os dois
 * escrevem na mesma conversa.
 */
export function useRequestFlow({
  projectId,
  sessionId,
  boot,
  turn,
  conversation,
  session,
  modelConfigured,
  onRecovered
}: RequestFlowOptions) {
  const lastProject = useRef<string | null>(null);
  const busy = () => boot.isRunning() || turn.isRunning();

  // O turno vai para a conversa aberta; se o envio acabou de abrir outro projeto, para a conversa padrão dele.
  const sessionFor = (id: string) => (id === projectId ? sessionId : undefined);
  // Quem grava o turno na conversa é o motor, quando o Boot termina (ADR-0019); o pedido só diz em qual conversa.
  const conversationFor = (id: string | undefined) => (id ? (sessionFor(id) ?? DEFAULT_SESSION_ID) : undefined);

  const settleTurn = async (id: string | undefined, text: string, record: BootRecord) => {
    if (!id) return;
    // Um pedido que parou por falta de conexão fica esperando; qualquer outro resultado encerra a espera.
    // A espera pertence ao projeto do pedido, que pode ainda não ser o aberto quando o resultado chega.
    conversation.of(id).awaiting.set(awaitingFromRecord(record, text));
    if (record.recoversBootId) onRecovered(record.id, record.recoversBootId);
    await session.refresh(id);
  };

  const prepareRequest = async (request: ComposerRequest) => {
    // Já há um pedido em preparo: este é descartado, e a tela não navega no lugar do primeiro.
    if (busy()) return true;
    lastProject.current = request.projectId;
    // Com modelo e projeto, texto livre vira conversa (ADR-0020). O tipo marcado e os anexos seguem pelo Boot, que sabe abrir
    // a tela certa; sem modelo, ou se o turno falhar, o Boot responde do jeito de sempre.
    const conversational =
      Boolean(request.projectId) &&
      modelConfigured === true &&
      !request.explicit &&
      !(request.attachments && request.attachments.length > 0);
    if (conversational && request.projectId) {
      boot.dismiss();
      if (await turn.ask(request.projectId, request.text, sessionFor(request.projectId))) {
        await session.refresh(request.projectId);
        return true;
      }
    } else {
      turn.reset();
    }
    // Sem tipo marcado, o Boot interpreta só o texto (Universal Intelligence). Hint/capacidade só quando a pessoa escolheu.
    const record = await boot.request({
      projectId: request.projectId,
      text: request.text,
      sessionId: conversationFor(request.projectId),
      ...(request.explicit ? { capabilityId: CAPABILITY_BY_KIND[request.kind] } : {}),
      ...(request.attachments && request.attachments.length > 0 ? { attachments: request.attachments } : {})
    });
    if (record) await settleTurn(request.projectId, request.text, record);
    return record !== null;
  };

  // O Boot antigo volta ao mesmo cartão do pedido novo; `null` quando já há um em preparo ou o motor não respondeu.
  const resumeBoot = async (bootId: string) => {
    if (!projectId || busy()) return null;
    turn.reset();
    lastProject.current = projectId;
    const record = await boot.resume(projectId, bootId, conversationFor(projectId));
    if (record) await settleTurn(projectId, record.request ?? '', record);
    return record;
  };

  const openBoot = async (bootId: string) => {
    if (!projectId || busy()) return null;
    turn.reset();
    lastProject.current = projectId;
    return boot.open(projectId, bootId);
  };

  const chooseCapability = (capabilityId: string) => {
    if (boot.state.status !== 'ready' || turn.isRunning()) return;
    const text = boot.state.text;
    const id = lastProject.current ?? projectId ?? undefined;
    void (async () => {
      const record = await boot.request({ projectId: id, text, capabilityId, sessionId: conversationFor(id) });
      if (record) await settleTurn(id, text, record);
    })();
  };

  // Consulta direta no projeto aberto (ex.: listar tarefas), sem AskKind.
  const runProjectShortcut = (shortcut: { text: string; capabilityId?: string }) => {
    if (!projectId || busy()) return;
    turn.reset();
    lastProject.current = projectId;
    void (async () => {
      const record = await boot.request({
        projectId,
        text: shortcut.text,
        sessionId: conversationFor(projectId),
        ...(shortcut.capabilityId ? { capabilityId: shortcut.capabilityId } : {})
      });
      if (record) await settleTurn(projectId, shortcut.text, record);
    })();
  };

  // A conexão que faltava existe: o pedido volta a rodar como a pessoa o escreveu, e a conversa continua de onde parou.
  const resumeAwaiting = (request: Pick<AwaitingRequest, 'text' | 'capabilityId'>) => {
    if (!projectId || busy()) return;
    turn.reset();
    conversation.awaiting.set(null);
    lastProject.current = projectId;
    void (async () => {
      const record = await boot.request({
        projectId,
        text: request.text,
        capabilityId: request.capabilityId,
        sessionId: conversationFor(projectId),
        continuesTurn: true
      });
      if (record) await settleTurn(projectId, request.text, record);
    })();
  };

  return { prepareRequest, resumeBoot, openBoot, chooseCapability, runProjectShortcut, resumeAwaiting };
}
