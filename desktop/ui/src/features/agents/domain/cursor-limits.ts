/** Limites honestos do Cursor↔Spock (sem APIs privadas). Usado na tela Usar na IDE. */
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
    body: 'A revisão ao encerrar é só sugerida: o Cursor ainda não tem hook de stop imposto pelo Spock.'
  }
] as const;

export const CURSOR_MCP_PATHS = {
  thisScreen: 'Nesta tela o Spock registra o servidor no mcp.json do seu usuário (~/.cursor), só para este projeto.',
  harness:
    'A integração completa do projeto (regra .mdc, AGENTS.md, hooks e .cursor/mcp.json da pasta) sai da tela Configurar, com o Cursor entre os ambientes.'
} as const;
