import type { IdeCapabilityDeclaration } from '@/shared/schema';

/** Limites honestos do Cursor↔Spock (fallback local se o motor ainda não manda capabilities). */
export const CURSOR_LIMITS = [
  {
    id: 'window',
    title: 'Janela de agentes',
    body: 'A regra .mdc (alwaysApply) e o MCP spock entregam o contexto. O hook de sessão pode chegar depois do primeiro pedido.'
  },
  {
    id: 'terminal',
    title: 'Terminal',
    body: 'O terminal não carrega .mdc. O bloco do Spock no AGENTS.md (e o MCP) é o que vale ali.'
  },
  {
    id: 'refresh',
    title: 'Contexto no meio da sessão',
    body: 'Não há hook por prompt. Se o contexto mudar, chame spock_context_bootstrap de novo.'
  },
  {
    id: 'review',
    title: 'Fim do turno',
    body: 'O Spock projeta stop com followup_message (só status=completed na janela). Ainda sem prova RealSession; o terminal não foi homologado.'
  }
] as const;

export const CURSOR_MCP_PATHS = {
  thisScreen: 'Nesta tela o Spock registra o servidor no mcp.json do seu usuário (~/.cursor), só para este projeto.',
  harness:
    'A integração completa do projeto (regra .mdc, AGENTS.md, hooks e .cursor/mcp.json da pasta) sai da tela Configurar, com o Cursor entre os ambientes.'
} as const;

const SURFACE_ORDER = ['window', 'terminal', 'mid_session', 'end_of_turn'] as const;

/** Prefere as linhas com Surface do motor; senão o fallback estático. */
export function cursorHonestyLimits(
  capabilities: readonly IdeCapabilityDeclaration[] | undefined
): readonly { id: string; title: string; body: string }[] {
  const fromMotor = (capabilities ?? [])
    .filter((row) => row.surface && row.title && row.note)
    .map((row) => ({
      id: row.surface!,
      title: row.title!,
      body: row.note!
    }));
  if (fromMotor.length === 0) return CURSOR_LIMITS;
  return [...fromMotor].sort(
    (a, b) =>
      SURFACE_ORDER.indexOf(a.id as (typeof SURFACE_ORDER)[number]) -
      SURFACE_ORDER.indexOf(b.id as (typeof SURFACE_ORDER)[number])
  );
}
