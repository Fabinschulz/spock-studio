import discoveryFixture from '@contracts/fixtures/golden/discovery.json';
import planFixture from '@contracts/fixtures/golden/plan.json';
import { render } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router';
import { vi } from 'vitest';

import { ConversationProvider, type ConversationStore } from '@/features/conversation-state';
import { ProjectSelectionProvider, type ProjectPickerPort } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { readHandoff, readHandoffBootId, readReturnTarget } from '@/shared/routing';

import { HomePage } from '../../home-page';

/** O `invoke` do Tauri: cada arquivo de teste o liga ao próprio `vi.mock`, e `hosted` diz que o motor está pronto. */
export const invoke = vi.fn();

export const project = { projectId: 'p-1', displayName: 'loja-api', displayPath: '~\\loja-api', recentId: 'r-1' };
export const recent = {
  id: 'r-1',
  displayName: 'loja-api',
  displayPath: '~\\loja-api',
  lastOpenedMs: 1,
  available: true
};

export const run = (runId: string, state: string) => ({
  runId,
  projectId: 'p-1',
  projectName: 'loja-api',
  kind: 'validate',
  state,
  startedAt: '2026-11-20T10:00:00Z',
  finishedAt: null,
  live: false,
  interrupted: false,
  changesApplied: false,
  reverted: false,
  canRevert: false,
  revertsRunId: null,
  error: null,
  operations: 0,
  pending: 0,
  notApplied: 0,
  tokens: null
});

/** O motor de mentira responde só o que o início pergunta. */
export interface Facts {
  model?: boolean;
  connections?: number;
  applied?: boolean | (() => boolean);
  /** O motor gravou o ambiente: quem testa vira o `applied` daqui em diante. */
  onApply?: () => void;
  runs?: unknown[];
  /** Há uma ferramenta de IA instalada no computador. */
  agent?: boolean;
  /** O Boot do motor: devolve a resposta (já no formato do contrato) ou lança, como o motor faria. */
  boot?: (method: string, params: Record<string, unknown>) => unknown;
  /** Os Boots anteriores do projeto, no formato do contrato; sem isso a lista vem vazia e o bloco some. */
  bootList?: () => unknown;
  /** As tarefas abertas que o motor já sincronizou, no formato do contrato. */
  openItems?: unknown;
  /** O turno de conversa do motor (ADR-0020), no formato do contrato; sem isso o método não existe, como num motor antigo. */
  conversation?: (params: Record<string, unknown>) => unknown;
  /** As mensagens que a sessão do projeto devolve ao ser lida. */
  sessionMessages?: () => unknown[];
  /** As conversas do projeto, no formato da lista do motor. */
  sessionList?: () => unknown[];
  /** As tarefas do ciclo que o motor conhece (`pipeline.task.list`); sem isso a leitura falha, como num motor que não responde. */
  pipelineTasks?: unknown[];
}

/** O turno que o motor grava na conversa quando o Boot termina (ADR-0019): a interface só o lê de volta. */
function turnOf(method: string, params: Record<string, unknown>, response: unknown) {
  const boot = (response as { boot?: { id: string; request?: string | null; result?: { headline?: string } | null } })
    .boot;
  if (!boot || !params.sessionId || (method !== 'boot.start' && method !== 'boot.resume')) return [];
  const text = method === 'boot.start' ? String(params.text ?? '') : (boot.request ?? '');
  const message = (role: string, body: string | null, bootId: string | null) => ({
    id: `msg-${Math.random().toString(16).slice(2, 14).padEnd(12, '0')}`,
    role,
    text: body,
    bootId,
    at: '2026-12-13T12:00:00Z'
  });
  return [
    ...(params.continuesTurn || !text ? [] : [message('user', text, null)]),
    message('assistant', boot.result?.headline ?? null, boot.id)
  ];
}

export function engine(facts: Facts): EngineClient {
  const written: unknown[] = [];
  return {
    request: vi.fn(async (method: string, params: Record<string, unknown>, schema) => {
      if (method === 'model.status') return schema.parse({ configured: facts.model ?? false, provider: 'anthropic' });
      if (method === 'connection.list')
        return { connections: Array(facts.connections ?? 0).fill({ health: { state: 'ok' } }) } as never;
      if (method === 'aitool.list')
        return schema.parse({
          tools: [
            {
              id: 'claude-code',
              name: 'Claude Code',
              binary: 'claude',
              installed: facts.agent ?? false,
              version: null,
              harnessSupport: true
            }
          ]
        });
      if (method === 'engineering.harness')
        return { applied: typeof facts.applied === 'function' ? facts.applied() : (facts.applied ?? false) } as never;
      if (method === 'harness.apply') {
        facts.onApply?.();
        return schema.parse({ runId: 'run-1' });
      }
      if (method === 'project.discover') return schema.parse(discoveryFixture);
      if (method === 'harness.plan') return schema.parse(planFixture);
      if (method === 'run.list')
        return schema.parse({
          runs: params.states ? [] : (facts.runs ?? []),
          nextCursor: null,
          summary: { total: 0, running: 0, awaitingApproval: 0, completed: 0, failed: 0 }
        });
      if (method === 'management.workitems' && facts.openItems) return schema.parse(facts.openItems);
      if (method === 'boot.list') return schema.parse(facts.bootList ? facts.bootList() : { boots: [] });
      if (method.startsWith('boot.') && facts.boot) {
        const response = facts.boot(method, params);
        written.push(...turnOf(method, params, response));
        return schema.parse(response);
      }
      if (method === 'conversation.turn' && facts.conversation) return schema.parse(facts.conversation(params));
      if (method === 'workspace.session.read')
        return schema.parse({
          session: {
            contract: 'workspace.session.v1',
            projectId: String(params.projectId ?? 'p-1'),
            version: 0,
            updatedAt: '2026-12-13T12:00:00Z',
            sessionId: String(params.sessionId ?? 'workspace'),
            messages: (params.sessionId ?? 'workspace') === 'workspace' ? (facts.sessionMessages?.() ?? written) : [],
            crumbs: []
          }
        });
      if (method === 'workspace.session.list') return schema.parse({ sessions: facts.sessionList?.() ?? [] });
      if (method === 'workspace.session.create')
        return schema.parse({
          session: {
            contract: 'workspace.session.v1',
            projectId: String(params.projectId ?? 'p-1'),
            sessionId: 'ses-000000000001',
            version: 0,
            updatedAt: '2026-12-13T12:00:00Z',
            messages: [],
            crumbs: []
          }
        });
      if (method === 'workspace.session.append')
        return schema.parse({
          session: {
            contract: 'workspace.session.v1',
            projectId: String(params.projectId ?? 'p-1'),
            version: 1,
            updatedAt: '2026-12-13T12:00:00Z',
            messages: Array.isArray(params.messages)
              ? (params.messages as { role: string; text?: string; bootId?: string }[]).map((item, index) => ({
                  id: `msg-${String(index).padStart(12, '0')}`,
                  role: item.role,
                  text: item.text ?? null,
                  bootId: item.bootId ?? null,
                  at: '2026-12-13T12:00:00Z'
                }))
              : [],
            crumbs: Array.isArray(params.crumbs)
              ? (params.crumbs as { route: string; label: string; bootId?: string }[]).map((item) => ({
                  route: item.route,
                  label: item.label,
                  bootId: item.bootId ?? null,
                  at: '2026-12-13T12:00:00Z'
                }))
              : []
          }
        });
      if (method === 'workflow.start') return schema.parse({ runId: 'run-pedido-1' });
      if (method === 'pipeline.task.list' && facts.pipelineTasks) return schema.parse({ tasks: facts.pipelineTasks });
      if (method === 'pipeline.task.open') throw new Error('sem ciclo neste teste');
      throw new Error(`método inesperado: ${method}`);
    }) as EngineClient['request'],
    onEvent: vi.fn().mockResolvedValue(() => undefined)
  };
}

function Where() {
  const { pathname, state } = useLocation();
  return (
    <>
      <p data-testid="where">{pathname}</p>
      <p data-testid="handoff">{readHandoff(state) ?? ''}</p>
      <p data-testid="handoff-boot">{readHandoffBootId(state) ?? ''}</p>
      <p data-testid="return">{readReturnTarget(state)?.label ?? ''}</p>
    </>
  );
}

export interface Options {
  /** A conversa guardada acima das rotas; passar a mesma a uma segunda montagem é voltar à Home depois de sair dela. */
  conversations?: ConversationStore;
  /** O projeto da última vez já aberto ao montar: a Home de quem volta de outra tela, com o projeto ainda escolhido. */
  restoreLast?: boolean;
  /** Onde a Home abre: o pedido vindo da paleta de comandos chega no estado da navegação. */
  entries?: Parameters<typeof MemoryRouter>[0]['initialEntries'];
  picker?: Partial<ProjectPickerPort>;
  client?: EngineClient;
  findShortcuts?: Parameters<typeof HomePage>[0]['findShortcuts'];
}

export function renderHome({
  picker = {},
  client = engine({}),
  findShortcuts,
  conversations,
  restoreLast,
  entries
}: Options = {}) {
  const port: ProjectPickerPort = { pick: vi.fn().mockResolvedValue(null), ...picker };
  const view = render(
    <AppProviders>
      <ProjectSelectionProvider picker={port} restoreLast={restoreLast}>
        <ConversationProvider store={conversations}>
          <MemoryRouter initialEntries={entries}>
            <HomePage client={client} findShortcuts={findShortcuts} />
            <Where />
          </MemoryRouter>
        </ConversationProvider>
      </ProjectSelectionProvider>
    </AppProviders>
  );
  return { port, client, unmount: view.unmount };
}

export const hosted = () => {
  (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
  invoke.mockResolvedValue('ready');
};
