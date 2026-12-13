import type { IdeDiagnostic } from '@/shared/schema';

/** Datas no passado fixo: o texto relativo ("hoje", "ontem") não entra nas asserções. */
const OCT_5 = '2026-10-05T13:00:00Z';
const OCT_4 = '2026-10-04T13:00:00Z';

const NO_DENIALS = { total: 0, lastAt: null, lastCode: null, byCode: [] };

export function ideFixture(overrides: Partial<IdeDiagnostic> & Pick<IdeDiagnostic, 'id' | 'name'>): IdeDiagnostic {
  return {
    configured: true,
    lastActivityAt: null,
    lastActivity: null,
    lastTool: null,
    lastContextVersion: null,
    contextState: 'unknown',
    endOfTurn: 'suggested',
    denials: NO_DENIALS,
    divergences: [],
    capabilities: [],
    ...overrides
  };
}

/** Uma IDE em dia, uma com contexto velho e recusas, e uma que nunca foi ligada: o que a tela precisa distinguir. */
export function diagnosticsFixture(overrides: Record<string, unknown> = {}) {
  return {
    projectId: 'p-1',
    contextVersion: 'ctx-9',
    generatedAt: '2026-10-06T09:00:00Z',
    ides: [
      ideFixture({
        id: 'claude-code',
        name: 'Claude Code',
        lastActivityAt: OCT_5,
        lastActivity: 'mcp-tool',
        lastTool: 'spock_project_briefing',
        lastContextVersion: 'ctx-9',
        contextState: 'current',
        endOfTurn: 'enforced',
        capabilities: [
          {
            capability: 'hook_stop',
            support: 'partially_supported',
            evidence: 'spock_projection',
            note: 'O Spock projeta Stop com decision/reason. Ainda sem prova RealSession.',
            surface: 'end_of_turn',
            title: 'Fim do turno'
          }
        ]
      }),
      ideFixture({
        id: 'cursor',
        name: 'Cursor',
        lastActivityAt: OCT_4,
        lastActivity: 'prompt-hook',
        lastContextVersion: 'ctx-7',
        contextState: 'stale',
        denials: {
          total: 3,
          lastAt: OCT_4,
          lastCode: 'POLICY_DENIED',
          byCode: [
            { code: 'PROJECT_NOT_BOUND', count: 2 },
            { code: 'POLICY_DENIED', count: 1 }
          ]
        },
        divergences: [
          { code: 'context-stale', message: 'Recebeu a versão ctx-7; a atual é ctx-9.' },
          { code: 'recent-denials', message: '3 acessos foram recusados.' }
        ],
        capabilities: [
          {
            capability: 'hook_stop',
            support: 'partially_supported',
            evidence: 'spock_projection',
            note: 'O Spock projeta stop com followup_message (só status=completed na janela). Ainda sem prova RealSession; o terminal não foi homologado.',
            surface: 'end_of_turn',
            title: 'Fim do turno'
          },
          {
            capability: 'initial_context',
            support: 'partially_supported',
            evidence: 'docs',
            note: 'A regra .mdc (alwaysApply) e o MCP spock entregam o contexto. O hook de sessão pode chegar depois do primeiro pedido.',
            surface: 'window',
            title: 'Janela de agentes'
          },
          {
            capability: 'initial_context',
            support: 'partially_supported',
            evidence: 'docs',
            note: 'O terminal não carrega .mdc. O bloco do Spock no AGENTS.md (e o MCP) é o que vale ali.',
            surface: 'terminal',
            title: 'Terminal'
          },
          {
            capability: 'prompt_injection',
            support: 'unsupported',
            evidence: 'docs',
            note: 'Não há hook por prompt. Se o contexto mudar, chame spock_context_bootstrap de novo.',
            surface: 'mid_session',
            title: 'Contexto no meio da sessão'
          }
        ]
      }),
      ideFixture({
        id: 'codex',
        name: 'Codex CLI',
        configured: false,
        divergences: [
          { code: 'not-configured', message: 'O Spock não está registrado nesta ferramenta.' },
          { code: 'never-seen', message: 'Nenhuma consulta chegou desta ferramenta.' }
        ],
        capabilities: [
          {
            capability: 'hook_stop',
            support: 'partially_supported',
            evidence: 'spock_projection',
            note: 'O Spock projeta Stop com decision/reason (mesmo formato Claude). Ainda sem prova RealSession.',
            surface: 'end_of_turn',
            title: 'Fim do turno'
          }
        ]
      })
    ],
    other: { activity: 0, denials: 0 },
    limitations: [
      'Só enxerga o que passa pelo Spock: o que a ferramenta lê direto do disco não aparece.',
      'O registro guarda os últimos 30 dias.'
    ],
    ...overrides
  };
}
