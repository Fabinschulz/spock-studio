import applyResult from '@contracts/fixtures/golden/apply-result.json';
import bootAnswered from '@contracts/fixtures/boot/start-answered.json';
import bootCapabilities from '@contracts/fixtures/boot/capabilities.json';
import bootClarify from '@contracts/fixtures/boot/start-clarify.json';
import bootHandoff from '@contracts/fixtures/boot/start-handoff.json';
import bootList from '@contracts/fixtures/boot/list.json';
import bootProject from '@contracts/fixtures/boot/project.json';
import discoveryFixture from '@contracts/fixtures/golden/discovery.json';
import planFixture from '@contracts/fixtures/golden/plan.json';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { ConversationProvider, createConversationStore, type ConversationStore } from '@/features/conversation-state';
import { ProjectPickError, ProjectSelectionProvider, type ProjectPickerPort } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { handoffState, readHandoff, readHandoffBootId, readReturnTarget } from '@/shared/routing';
import { bootListSchema, runResultSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { HomePage } from './home-page';

const invoke = vi.fn();
vi.mock('@tauri-apps/api/core', () => ({ invoke: (...args: unknown[]) => invoke(...args) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn().mockResolvedValue(() => undefined) }));
// Só o preparo do ambiente acompanha uma gravação na Home: o acompanhamento real depende de eventos e de releitura periódica.
vi.mock('@/features/configure-project', async (original) => ({
  ...(await original<Record<string, unknown>>()),
  waitForRun: vi.fn(async (_api: unknown, start: () => Promise<string>) => {
    await start();
    return runResultSchema.parse(applyResult);
  })
}));

const project = { projectId: 'p-1', displayName: 'loja-api', displayPath: '~\\loja-api', recentId: 'r-1' };
const recent = { id: 'r-1', displayName: 'loja-api', displayPath: '~\\loja-api', lastOpenedMs: 1, available: true };

const run = (runId: string, state: string) => ({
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
interface Facts {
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

function engine(facts: Facts): EngineClient {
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

interface Options {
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

function renderHome({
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

const hosted = () => {
  (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
  invoke.mockResolvedValue('ready');
};

beforeEach(() => {
  window.localStorage.clear();
  invoke.mockReset();
});

afterEach(() => {
  delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__;
});

/** Home com a lista de tarefas aberta e a tarefa APP-2 escolhida: o card do pedido já está na conversa. */
const startsOf = (client: EngineClient) =>
  vi.mocked(client.request).mock.calls.filter(([method]) => method === 'workflow.start');

async function pickedTaskRequest() {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
  const taskBoot = {
    ...bootHandoff,
    boot: {
      ...bootHandoff.boot,
      intent: { ...bootHandoff.boot.intent, capabilityId: 'composite.task_to_development' },
      result: { ...bootHandoff.boot.result, route: null, routeLabel: null }
    }
  };
  const item = (key: string, title: string) => ({
    source: 'jira',
    key,
    title,
    type: 'Story',
    status: 'A fazer',
    statusCategory: 'todo',
    priority: null,
    url: `https://example.test/${key}`,
    updatedAt: '2026-12-08T10:00:00Z',
    assignees: []
  });
  const openItems = {
    projectId: 'p-1',
    generatedAt: '2026-12-09T12:00:00Z',
    complete: true,
    total: 1,
    items: [item('APP-2', 'Cobrar frete por região')],
    limitations: []
  };
  const client = engine({ model: true, boot: () => taskBoot, openItems });
  renderHome({ picker: withProject, client });
  await userEvent.type(field(), 'Quero que atue nas tarefas disponiveis no Jira{Enter}');
  const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
  await userEvent.click(await within(card).findByRole('button', { name: /Ver a tarefa APP-2/ }));
  await userEvent.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));
  await screen.findByRole('region', { name: 'Pedido de engenharia' });
  return client;
}

describe('Início · quem ainda não tem projeto', () => {
  it('pergunta o que a pessoa quer fazer e oferece o caminho para começar', () => {
    renderHome();

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que vamos construir hoje?');
    expect(screen.getByRole('button', { name: 'Abrir projeto' })).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Sugestões para começar' })).not.toBeInTheDocument();
    // Sem cartões de configuração nem guia de primeiros passos: a Home é a conversa.
    expect(screen.queryByText(/Seu próximo passo|Primeiros passos/)).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Explorar o Spock' })).not.toBeInTheDocument();
  });

  it('conectar o primeiro projeto pede a pasta e só segue com ela', async () => {
    const { port } = renderHome();

    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));

    expect(port.pick).toHaveBeenCalled();
    expect(screen.getByTestId('where')).toHaveTextContent(/^\/$/);
  });

  it('quem já abriu projetos antes é convidado a abrir um, não a conectar o primeiro', async () => {
    renderHome({ picker: { recents: vi.fn().mockResolvedValue([recent]) } });

    expect(await screen.findByRole('button', { name: 'Abrir projeto' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Projetos recentes' })).toBeInTheDocument();
  });
});

describe('Início · tirar da lista', () => {
  /** O host de mentira guarda a lista: depois de esquecer, a próxima leitura já vem sem o projeto. */
  function pickerWithRecents(options: { forgetFails?: boolean } = {}) {
    let listed = [recent];
    const forgetRecent = vi.fn(async () => {
      if (options.forgetFails) throw new ProjectPickError('RECENT_SAVE_FAILED', 'Não foi possível atualizar a lista.');
      listed = [];
    });
    const restoreRecent = vi.fn(async () => {
      listed = [recent];
    });
    return { picker: { recents: vi.fn(async () => listed), forgetRecent, restoreRecent }, forgetRecent, restoreRecent };
  }

  it('a lixeira tira o projeto só da lista, avisa que ele não foi excluído e Desfazer o traz de volta', async () => {
    const { picker, forgetRecent, restoreRecent } = pickerWithRecents();
    renderHome({ picker });

    const region = await screen.findByRole('region', { name: 'Projetos recentes' });
    await userEvent.click(within(region).getByRole('button', { name: 'Remover da lista: loja-api' }));

    expect(forgetRecent).toHaveBeenCalledWith('r-1');
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Projetos recentes' })).not.toBeInTheDocument());
    expect(screen.getByRole('status')).toHaveTextContent('O projeto não foi excluído');

    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));

    expect(restoreRecent).toHaveBeenCalledWith('r-1');
    expect(await screen.findByRole('region', { name: 'Projetos recentes' })).toBeInTheDocument();
  });

  it('se o host não consegue guardar a remoção, o projeto continua na lista e a pessoa é avisada', async () => {
    const { picker } = pickerWithRecents({ forgetFails: true });
    renderHome({ picker });

    const region = await screen.findByRole('region', { name: 'Projetos recentes' });
    await userEvent.click(within(region).getByRole('button', { name: 'Remover da lista: loja-api' }));

    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent(
        'Não foi possível atualizar a lista. O projeto continua na lista.'
      )
    );
    expect(screen.getByRole('region', { name: 'Projetos recentes' })).toBeInTheDocument();
  });

  it('só as execuções que terminaram têm lixeira, e tirar uma não apaga a execução', async () => {
    hosted();
    const client = engine({ runs: [run('r-1', 'failed'), run('r-2', 'completed')] });
    renderHome({ client });

    const activity = await screen.findByRole('region', { name: 'Atividade recente' });
    const [firstTrash] = within(activity).getAllByRole('button', { name: /^Remover da lista/ });
    await userEvent.click(firstTrash!);

    expect(within(activity).getAllByRole('button', { name: /^Remover da lista/ })).toHaveLength(1);
    expect(screen.getByRole('status')).toHaveTextContent('A execução continua registrada');
    expect(JSON.parse(window.localStorage.getItem('spock.home.hidden.runs') ?? '[]')).toHaveLength(1);
    expect(client.request).not.toHaveBeenCalledWith(
      expect.stringMatching(/delete|remove|forget/i),
      expect.anything(),
      expect.anything()
    );

    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));
    expect(within(activity).getAllByRole('button', { name: /^Remover da lista/ })).toHaveLength(2);
  });

  it('a Home continua sem violações de acessibilidade com a lista de recentes', async () => {
    const { picker } = pickerWithRecents();
    renderHome({ picker });
    await screen.findByRole('region', { name: 'Projetos recentes' });

    await expectNoA11yViolations(document.body);
  });
});

// O tipo só vale quando a pessoa marca: sem marca, o chip de tipo não existe e o Spock interpreta o texto.
function expectActivityKindsClosed() {
  expect(screen.queryByRole('menu', { name: 'Tipo de atividade' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Deixar o Spock interpretar' })).not.toBeInTheDocument();
}

async function chooseKind(name: string) {
  await userEvent.click(screen.getByRole('button', { name: 'Tipo de atividade' }));
  await userEvent.click(screen.getByRole('menuitemradio', { name }));
}

describe('Início · cartões de começo', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  const entry = () => screen.getByLabelText('O que você deseja fazer?') as HTMLTextAreaElement;

  async function openProject() {
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }

  it('com projeto aberto, as sugestões preenchem a entrada sem enviar', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({}) });
    await openProject();

    const chips = screen.getByRole('list', { name: 'Sugestões para começar' });
    expect(within(chips).getByRole('button', { name: 'Investigar um bug' })).toBeInTheDocument();
    expect(within(chips).getByRole('button', { name: 'Preparar implementação' })).toBeInTheDocument();

    await userEvent.click(within(chips).getByRole('button', { name: 'Analisar projeto' }));

    expect(entry()).toHaveValue('Quais são os principais problemas de arquitetura deste projeto?');
    // A sugestão só preenche o texto: o Spock interpreta; o tipo fica opcional e fechado.
    expectActivityKindsClosed();
    expect(entry()).toHaveFocus();
    expect(screen.getByTestId('where')).toHaveTextContent('/configurar');
  });

  it('clicar de novo na mesma sugestão devolve o texto, mesmo depois de a pessoa editar', async () => {
    hosted();
    renderHome({ picker: withProject });
    await openProject();

    const chip = within(screen.getByRole('list', { name: 'Sugestões para começar' })).getByRole('button', {
      name: 'Investigar um bug'
    });

    await userEvent.click(chip);
    await userEvent.clear(entry());
    await userEvent.type(entry(), 'outra coisa');
    await userEvent.click(chip);

    expect(entry()).toHaveValue('Investigue este bug: ');
    expectActivityKindsClosed();
  });
});

describe('Início · a complexidade fica por trás', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };

  async function openReadyProject() {
    hosted();
    renderHome({ picker: withProject, client: engine({ model: true, applied: true, connections: 2 }) });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }

  it('o estado padrão não usa o vocabulário interno do Spock', async () => {
    await openReadyProject();
    await screen.findByRole('button', { name: /loja-api.*Projeto conectado/ });

    const visible = document.body.textContent ?? '';
    for (const term of ['Boot', 'MCP', 'RAG', 'harness', 'Harness', 'capacidade', 'pipeline', 'juiz', 'juízes']) {
      expect(visible, `"${term}" apareceu na Home`).not.toContain(term);
    }
  });

  it('a faixa de situação, aberta, também fica sem o vocabulário interno', async () => {
    await openReadyProject();
    await userEvent.click(await screen.findByRole('button', { name: /loja-api.*Projeto conectado/ }));
    const strip = await screen.findByRole('list', { name: 'Situação do projeto' });

    for (const term of ['Boot', 'MCP', 'RAG', 'harness', 'Harness', 'capacidade', 'pipeline', 'Provedor']) {
      expect(strip.textContent ?? '', `"${term}" apareceu na faixa de situação`).not.toContain(term);
    }
    expect(within(strip).getByText('Ambiente')).toBeInTheDocument();
  });

  it('o projeto é um seletor compacto, e o estado dele só abre sob pedido', async () => {
    await openReadyProject();

    expect(screen.queryByRole('list', { name: 'Situação do projeto' })).not.toBeInTheDocument();
    await userEvent.click(await screen.findByRole('button', { name: /loja-api.*Projeto conectado/ }));

    const panel = await screen.findByRole('dialog', { name: 'Projeto loja-api' });
    expect(within(panel).getByRole('list', { name: 'Situação do projeto' })).toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Trocar de projeto' })).toBeInTheDocument();
  });

  it('as conversas e os pedidos anteriores ficam num painel, sem tirar a conversa da tela', async () => {
    await openReadyProject();

    expect(screen.queryByRole('region', { name: 'Pedidos recentes' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Conversas' }));

    expect(await screen.findByRole('button', { name: 'Fechar as conversas' })).toBeInTheDocument();
    expect(screen.getByTestId('where')).toHaveTextContent('/configurar');
  });
});

describe('Início · com projeto aberto', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };

  async function openProject() {
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }

  it('com projeto, a Home mostra só o campo e as sugestões', async () => {
    renderHome({ picker: withProject });
    await openProject();

    const chips = screen.getByRole('list', { name: 'Sugestões para começar' });
    expect(
      within(chips)
        .getAllByRole('button')
        .map((button) => button.textContent)
    ).toEqual(['Investigar um bug', 'Listar tarefas', 'Preparar implementação', 'Analisar projeto']);
    expect(screen.queryByRole('region', { name: 'Recursos do projeto' })).not.toBeInTheDocument();
  });

  it('as sugestões saem quando a conversa começa', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootAnswered }) });
    await openProject();

    await userEvent.type(
      screen.getByRole('textbox', { name: 'O que você deseja fazer?' }),
      'Quais tecnologias?{Enter}'
    );
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    expect(screen.queryByRole('list', { name: 'Sugestões para começar' })).not.toBeInTheDocument();
  });

  it('a atividade recente aparece só quando há o que mostrar, e cada linha abre o detalhe', async () => {
    hosted();
    renderHome({ client: engine({ runs: [run('r-1', 'failed'), run('r-2', 'completed')] }) });

    const activity = await screen.findByRole('region', { name: 'Atividade recente' });
    expect(within(activity).getAllByRole('button', { name: /^(?!Remover)/ })).toHaveLength(2);
    expect(within(activity).getAllByRole('button', { name: /^Remover da lista/ })).toHaveLength(2);
    expect(within(activity).getByRole('button', { name: /Validação.*Falhou/ })).toHaveAttribute(
      'aria-haspopup',
      'dialog'
    );
    expect(within(activity).getByRole('link', { name: 'Ver toda a atividade' })).toHaveAttribute('href', '/execucoes');
  });

  it('sem execuções, ou fora do aplicativo, não há bloco de atividade', async () => {
    renderHome({ client: engine({ runs: [run('r-1', 'failed')] }) });

    expect(screen.queryByRole('region', { name: 'Atividade recente' })).not.toBeInTheDocument();
  });
});

describe('Início · entrada de pedidos', () => {
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });

  it('o tipo fica num menu; a pessoa marca, a escolha aparece ao lado do campo e dá para desfazer', async () => {
    renderHome();
    expectActivityKindsClosed();

    await chooseKind('Nova ideia');
    expect(screen.getByText('Nova ideia')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Tipo de atividade' }));
    expect(screen.getByRole('menuitemradio', { name: 'Nova ideia' })).toHaveAttribute('aria-checked', 'true');
    await userEvent.keyboard('{Escape}');

    await userEvent.click(screen.getByRole('button', { name: 'Deixar o Spock interpretar' }));
    expectActivityKindsClosed();
  });

  it('oferece os quatro caminhos no menu, com nomes que dizem para que servem', async () => {
    renderHome();
    await userEvent.click(screen.getByRole('button', { name: 'Tipo de atividade' }));

    expect(screen.getAllByRole('menuitemradio').map((item) => item.textContent)).toEqual([
      'Pedido de engenharia',
      'Pergunta sobre o código',
      'Pergunta sobre o andamento',
      'Nova ideia'
    ]);
  });

  it('uma pergunta sem vocabulário de gestão é sobre o código, e segue para a tela de agentes', async () => {
    renderHome({ picker: { pick: vi.fn().mockResolvedValue(project) } });

    await userEvent.type(field(), 'Como funciona a autenticação?{Enter}');

    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/agentes'));
    expect(screen.getByTestId('handoff')).toHaveTextContent('Como funciona a autenticação?');
  });

  it('avisa quando o caminho marcado usa um modelo de IA e nenhum está conectado, e diz onde conectar', async () => {
    hosted();
    renderHome({ client: engine({ model: false, agent: true }) });

    await chooseKind('Pergunta sobre o andamento');

    const notice = await screen.findByRole('note');
    expect(notice).toHaveTextContent(/usa um modelo de IA.*nenhum está conectado/);
    expect(within(notice).getByRole('link', { name: 'Conectar um modelo de IA' })).toHaveAttribute(
      'href',
      '/conexoes/modelos'
    );
    expect(field()).toHaveAccessibleDescription(/nenhum está conectado/);
  });

  it('avisa quando a pergunta sobre o código não tem ferramenta de IA instalada para responder', async () => {
    hosted();
    renderHome({ client: engine({ model: true, agent: false }) });

    await chooseKind('Pergunta sobre o código');

    expect(await screen.findByRole('note')).toHaveTextContent(/nenhuma foi encontrada/);
  });

  it('não avisa nada enquanto o tipo não foi marcado; avisa ao marcar um que depende do que falta', async () => {
    hosted();
    const { client } = renderHome({ client: engine({ model: false, agent: false }) });
    await userEvent.type(field(), 'trocar a cor do botão');
    await waitFor(() => expect(client.request).toHaveBeenCalledWith('aitool.list', {}, expect.anything()));
    await waitFor(() => expect(client.request).toHaveBeenCalledWith('model.status', {}, expect.anything()));

    expect(screen.queryByRole('note')).not.toBeInTheDocument();

    await chooseKind('Pergunta sobre o andamento');
    expect(await screen.findByRole('note')).toBeInTheDocument();
  });

  it('fora do aplicativo não há motor para perguntar, então não há aviso', async () => {
    renderHome();

    await userEvent.type(field(), 'Quais são os riscos do projeto?');

    expect(screen.queryByRole('note')).not.toBeInTheDocument();
  });

  it('só envia com texto, e o campo diz como enviar e o que falta', async () => {
    renderHome();

    expect(screen.getByRole('button', { name: 'Enviar' })).toBeDisabled();
    expect(field()).toHaveAccessibleDescription(/Ao enviar, você escolhe a pasta do projeto/);
    expect(field()).toHaveAccessibleDescription(/Enter envia; Shift\+Enter quebra a linha/);

    await userEvent.type(field(), 'trocar o contrato de autenticação');

    expect(screen.getByRole('button', { name: 'Enviar' })).toBeEnabled();
  });

  it('Enter leva o texto à tela que trata o pedido, depois de escolher a pasta', async () => {
    const { port } = renderHome({ picker: { pick: vi.fn().mockResolvedValue(project) } });

    await userEvent.type(field(), 'trocar o contrato de autenticação{Enter}');

    expect(port.pick).toHaveBeenCalled();
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/pedido'));
    expect(screen.getByTestId('handoff')).toHaveTextContent('trocar o contrato de autenticação');
  });

  it('Shift+Enter quebra a linha em vez de continuar', async () => {
    renderHome();

    await userEvent.type(field(), 'primeira linha{Shift>}{Enter}{/Shift}segunda');

    expect(field()).toHaveValue('primeira linha\nsegunda');
    expect(screen.getByTestId('where')).toHaveTextContent(/^\/$/);
  });

  it('quem desiste de escolher a pasta fica onde estava, com o texto', async () => {
    renderHome();

    await userEvent.type(field(), 'trocar o contrato de autenticação');
    await userEvent.click(screen.getByRole('button', { name: 'Enviar' }));

    expect(screen.getByTestId('where')).toHaveTextContent(/^\/$/);
    expect(field()).toHaveValue('trocar o contrato de autenticação');
  });

  it('oferece as telas relacionadas ao texto, para quem procurava um lugar', async () => {
    const findShortcuts = vi.fn(() => [{ id: 's', label: 'Serviços', hint: 'Conexões', to: '/integracoes' }]);
    renderHome({ findShortcuts });

    await userEvent.type(field(), 'configure as integrações');

    const shortcuts = screen.getByRole('navigation', { name: 'Telas relacionadas ao que você escreveu' });
    expect(within(shortcuts).getByRole('link', { name: /Serviços/ })).toHaveAttribute('href', '/integracoes');
    expect(findShortcuts).toHaveBeenLastCalledWith('configure as integrações');
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    renderHome();
    await userEvent.type(field(), 'analise meu projeto');

    await expectNoA11yViolations(document.body);
  });
});

describe('Início · o pedido passa pelo Boot', () => {
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };

  async function openProject() {
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }

  const bootCalls = (client: EngineClient) =>
    vi
      .mocked(client.request)
      .mock.calls.filter(([method]) => String(method).startsWith('boot.') && method !== 'boot.list');

  it('depois de enviar, o campo fica livre para a próxima mensagem', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootAnswered }) });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    expect(field()).toHaveValue('');
  });

  it('o contexto técnico do preparo fica recolhido até a pessoa pedir', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootAnswered }) });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    const summary = screen.getByText('Ver como o Spock chegou nisso');
    expect(summary.closest('details')).not.toHaveAttribute('open');
  });

  it('uma pergunta de leitura mostra o que o Spock consultou, sem sair da tela e sem alterar nada', async () => {
    hosted();
    const client = engine({ boot: () => bootAnswered });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(within(card).getByText('Consultado')).toBeInTheDocument();
    expect(within(card).getByText('Nenhuma alteração foi feita no projeto.')).toBeInTheDocument();
    expect(screen.getByTestId('where')).toHaveTextContent(/^\/$/);
    const [method, params] = bootCalls(client)[0]!;
    expect(method).toBe('boot.start');
    expect(params).toMatchObject({
      projectId: 'p-1',
      text: 'Quais tecnologias o projeto usa?',
      source: 'home'
    });
    expect(params).not.toHaveProperty('capabilityId');
    expect(params).not.toHaveProperty('hint');
  });

  it('o pedido diz em qual conversa o motor grava o turno, e a interface não grava mensagem nenhuma', async () => {
    hosted();
    const client = engine({ boot: () => bootAnswered });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(bootCalls(client)[0]![1]).toMatchObject({ projectId: 'p-1', sessionId: 'workspace' });
    expect(bootCalls(client)[0]![1]).not.toHaveProperty('continuesTurn');
    // O turno que o motor gravou volta pela leitura da conversa.
    const timeline = await screen.findByRole('list', { name: 'Conversa deste projeto' });
    expect(within(timeline).getByText('Quais tecnologias o projeto usa?')).toBeInTheDocument();
    const writes = vi
      .mocked(client.request)
      .mock.calls.filter(
        ([method, args]) => method === 'workspace.session.append' && 'messages' in (args as Record<string, unknown>)
      );
    expect(writes).toHaveLength(0);
  });

  it('um pedido vindo da paleta de comandos segue pelo Boot uma vez só e não fica no histórico', async () => {
    hosted();
    const client = engine({ boot: () => bootAnswered });
    const restorable = { ...withProject, openRecent: vi.fn().mockResolvedValue(project) };
    renderHome({
      picker: restorable,
      client,
      restoreLast: true,
      entries: [{ pathname: '/', state: handoffState('Quais tecnologias o projeto usa?') }]
    });

    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    const starts = bootCalls(client).filter(([method]) => method === 'boot.start');
    expect(starts).toHaveLength(1);
    expect(starts[0]![1]).toMatchObject({ projectId: 'p-1', text: 'Quais tecnologias o projeto usa?', source: 'home' });
    expect(starts[0]![1]).not.toHaveProperty('capabilityId');
    expect(screen.getByTestId('where')).toHaveTextContent(/^\/$/);
  });

  it('abrir a tela sugerida leva o texto junto, como antes', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootHandoff }) });

    await userEvent.type(field(), 'Configurar meu ambiente{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await userEvent.click(within(card).getByRole('button', { name: /Configurar|Abrir/ }));

    expect(screen.getByTestId('where')).toHaveTextContent('/configurar');
    expect(screen.getByTestId('handoff')).toHaveTextContent('Configurar meu ambiente');
    expect(screen.getByTestId('handoff-boot')).toHaveTextContent(bootHandoff.boot.id);
  });

  it('abrir a tela sugerida grava crumb na sessão e o chip reabre a rota', async () => {
    hosted();
    const client = engine({ boot: () => bootHandoff });
    const routeLabel = bootHandoff.boot.result?.routeLabel ?? 'Abrir';
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Configurar meu ambiente{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await userEvent.click(within(card).getByRole('button', { name: /Configurar|Abrir/ }));

    await waitFor(() => {
      const crumbCall = vi
        .mocked(client.request)
        .mock.calls.find(
          ([method, params]) =>
            method === 'workspace.session.append' && Array.isArray((params as { crumbs?: unknown }).crumbs)
        );
      expect(crumbCall).toBeTruthy();
      expect(crumbCall![1]).toMatchObject({
        projectId: 'p-1',
        crumbs: [{ route: '/configurar', label: routeLabel, bootId: bootHandoff.boot.id }]
      });
    });

    const crumbs = await screen.findByRole('list', { name: 'Telas abertas nesta conversa' });
    expect(within(crumbs).getByRole('button', { name: routeLabel })).toBeInTheDocument();
  });

  it('o segundo Boot da conversa mostra Continuacao na timeline', async () => {
    hosted();
    const at = '2026-12-13T12:00:00Z';
    const messages = [
      { id: 'msg-000000000001', role: 'user', text: 'Primeiro pedido', bootId: null, at },
      {
        id: 'msg-000000000002',
        role: 'assistant',
        text: 'Primeira resposta.',
        bootId: 'boot-000000000001',
        at
      },
      { id: 'msg-000000000003', role: 'user', text: 'Segundo pedido', bootId: null, at },
      {
        id: 'msg-000000000004',
        role: 'assistant',
        text: 'Segunda resposta.',
        bootId: 'boot-000000000002',
        at
      }
    ];
    const base = engine({});
    const client = {
      ...base,
      request: vi.fn(async (method: string, params: Record<string, unknown>, schema) => {
        if (method === 'workspace.session.read') {
          return schema.parse({
            session: {
              contract: 'workspace.session.v1',
              projectId: 'p-1',
              version: 2,
              updatedAt: at,
              messages,
              crumbs: []
            }
          });
        }
        return base.request(method as never, params, schema);
      })
    } as unknown as EngineClient;
    renderHome({ picker: withProject, client });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));

    const timeline = await screen.findByRole('list', { name: 'Conversa deste projeto' });
    expect(within(timeline).getAllByTestId('turn-relation')).toHaveLength(1);
    expect(within(timeline).getByTestId('turn-relation')).toHaveTextContent('Novo pedido nesta conversa');
  });

  it('reenviar o mesmo texto da última mensagem pede confirmação antes de criar outro pedido', async () => {
    hosted();
    const at = '2026-12-13T12:00:00Z';
    const messages = [
      { id: 'msg-000000000001', role: 'user', text: 'Liste as tarefas do Jira', bootId: null, at },
      { id: 'msg-000000000002', role: 'assistant', text: 'Duas conexões.', bootId: 'boot-000000000001', at }
    ];
    const base = engine({});
    const client = {
      ...base,
      request: vi.fn(async (method: string, params: Record<string, unknown>, schema) => {
        if (method === 'workspace.session.read') {
          return schema.parse({
            session: {
              contract: 'workspace.session.v1',
              projectId: 'p-1',
              version: 2,
              updatedAt: at,
              messages,
              crumbs: []
            }
          });
        }
        return base.request(method as never, params, schema);
      })
    } as unknown as EngineClient;
    renderHome({ picker: withProject, client });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));

    await screen.findByRole('list', { name: 'Conversa deste projeto' });
    const field = screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
    await userEvent.type(field, 'Liste as tarefas do Jira{Enter}');

    expect(await screen.findByText(/Você já enviou este mesmo pedido/)).toBeInTheDocument();
    expect(field).toHaveValue('Liste as tarefas do Jira');
  });

  it('"atue na tarefa": com o ambiente pronto o cartão lista as tarefas abertas e escolher uma abre o pedido com ela', async () => {
    hosted();
    const taskBoot = {
      ...bootHandoff,
      boot: {
        ...bootHandoff.boot,
        intent: { ...bootHandoff.boot.intent, capabilityId: 'composite.task_to_development' },
        result: { ...bootHandoff.boot.result, route: null, routeLabel: null }
      }
    };
    const openItems = {
      projectId: 'p-1',
      generatedAt: '2026-12-09T12:00:00Z',
      complete: true,
      total: 2,
      items: [
        {
          source: 'jira',
          key: 'APP-2',
          title: 'Cobrar frete por região',
          type: 'Story',
          status: 'Em andamento',
          statusCategory: 'inProgress',
          priority: 'Alta',
          url: 'https://example.test/APP-2',
          updatedAt: '2026-12-08T10:00:00Z',
          assignees: ['ana']
        },
        {
          source: 'jira',
          key: 'APP-1',
          title: 'Corrigir arredondamento',
          type: 'Bug',
          status: 'A fazer',
          statusCategory: 'todo',
          priority: null,
          url: 'https://example.test/APP-1',
          updatedAt: '2026-12-05T10:00:00Z',
          assignees: []
        }
      ],
      limitations: []
    };
    renderHome({ picker: withProject, client: engine({ boot: () => taskBoot, openItems }) });

    await userEvent.type(field(), 'Quero que atue nas tarefas disponiveis no Jira{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await userEvent.click(
      await within(card).findByRole('button', { name: 'Ver a tarefa APP-2: Cobrar frete por região' })
    );
    await userEvent.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));

    // O pedido se prepara na própria conversa, com o objetivo da tarefa já escrito, e a tela não muda.
    const request = await screen.findByRole('region', { name: 'Pedido de engenharia' });
    expect(within(request).getByRole('textbox', { name: /Objetivo/ })).toHaveValue(
      'Atuar na tarefa APP-2: Cobrar frete por região'
    );
    expect(screen.getByTestId('where')).toHaveTextContent('/');
    expect(screen.getByTestId('where')).not.toHaveTextContent('/pedido');
    // A prévia da tarefa já cumpriu o papel: não fica por cima do pedido.
    expect(screen.queryByText('Prévia da tarefa')).not.toBeInTheDocument();
  });

  it('o pedido da tarefa: "Mais opções" leva o objetivo ao formulário completo, "Fechar" o dispensa', async () => {
    hosted();
    const client = await pickedTaskRequest();

    await userEvent.click(
      within(screen.getByRole('region', { name: 'Pedido de engenharia' })).getByRole('button', { name: 'Fechar' })
    );
    expect(screen.queryByRole('region', { name: 'Pedido de engenharia' })).not.toBeInTheDocument();
    expect(startsOf(client)).toHaveLength(0);

    await userEvent.click(await screen.findByRole('button', { name: /Ver a tarefa APP-2/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Mais opções' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/pedido');
    expect(screen.getByTestId('handoff')).toHaveTextContent('Atuar na tarefa APP-2: Cobrar frete por região');
    expect(screen.getByTestId('handoff-boot')).toHaveTextContent(bootHandoff.boot.id);
  });

  it('o pedido da tarefa: iniciar leva ao ciclo da tarefa dentro da conversa, sem trocar de tela', async () => {
    hosted();
    const client = await pickedTaskRequest();

    await userEvent.click(screen.getByRole('button', { name: 'Iniciar pedido' }));

    expect(await screen.findByRole('heading', { name: 'Ciclo de APP-2' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Pedido de engenharia' })).not.toBeInTheDocument();
    expect(screen.getByTestId('where')).not.toHaveTextContent('/execucao');
    expect(startsOf(client)).toHaveLength(1);
    // O Boot que mostrou a lista segue com o pedido: vai ao diário da execução e ao rastro da tarefa do ciclo.
    expect(startsOf(client)[0]?.[1]).toMatchObject({ input: { bootId: bootHandoff.boot.id } });
    const opened = vi.mocked(client.request).mock.calls.find(([method]) => method === 'pipeline.task.open');
    expect(opened?.[1]).toMatchObject({ bootId: bootHandoff.boot.id });
  });

  it('tirar uma tarefa da lista só a esconde daqui: ela continua no Jira, e dá para desfazer ou mostrar de novo', async () => {
    hosted();
    const taskBoot = {
      ...bootHandoff,
      boot: {
        ...bootHandoff.boot,
        intent: { ...bootHandoff.boot.intent, capabilityId: 'composite.task_to_development' },
        result: { ...bootHandoff.boot.result, route: null, routeLabel: null }
      }
    };
    const item = (key: string, title: string, statusCategory: string) => ({
      source: 'jira',
      key,
      title,
      type: 'Story',
      status: statusCategory === 'inProgress' ? 'Em andamento' : 'A fazer',
      statusCategory,
      priority: null,
      url: `https://example.test/${key}`,
      updatedAt: '2026-12-08T10:00:00Z',
      assignees: []
    });
    const openItems = {
      projectId: 'p-1',
      generatedAt: '2026-12-09T12:00:00Z',
      complete: true,
      total: 2,
      items: [item('APP-2', 'Cobrar frete por região', 'inProgress'), item('APP-1', 'Corrigir arredondamento', 'todo')],
      limitations: []
    };
    const client = engine({ boot: () => taskBoot, openItems });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quero que atue nas tarefas disponiveis no Jira{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await userEvent.click(
      await within(card).findByRole('button', { name: 'Remover da lista: APP-1: Corrigir arredondamento' })
    );

    expect(within(card).queryByRole('button', { name: /Ver a tarefa APP-1/ })).not.toBeInTheDocument();
    expect(screen.getByText('Tarefa APP-1 removida da lista. Ela continua no Jira.')).toBeInTheDocument();
    expect(client.request).not.toHaveBeenCalledWith(
      expect.stringMatching(/delete|remove|transition/i),
      expect.anything(),
      expect.anything()
    );

    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));
    expect(await within(card).findByRole('button', { name: /Ver a tarefa APP-1/ })).toBeInTheDocument();
  });

  it('enquanto o motor ainda manda preparar o ambiente, a lista de tarefas não aparece', async () => {
    hosted();
    const client = engine({
      boot: () => ({
        ...bootHandoff,
        boot: {
          ...bootHandoff.boot,
          intent: { ...bootHandoff.boot.intent, capabilityId: 'composite.task_to_development' }
        }
      })
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quero que atue nas tarefas disponiveis no Jira{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    expect(within(card).queryByText('Em qual tarefa trabalhar?')).not.toBeInTheDocument();
    expect(client.request).not.toHaveBeenCalledWith('management.workitems', expect.anything(), expect.anything());
  });

  it('o tipo marcado de propósito vai como capacidade, sem interpretar o texto', async () => {
    hosted();
    const client = engine({ boot: () => bootAnswered });
    renderHome({ picker: withProject, client });

    await chooseKind('Nova ideia');
    await userEvent.type(field(), 'um aplicativo de entregas{Enter}');

    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(bootCalls(client)[0]![1]).toMatchObject({ capabilityId: 'ideas.idea_to_project' });
    expect(bootCalls(client)[0]![1]).not.toHaveProperty('hint');
  });

  it('pedido ambíguo vira pergunta, e escolher uma opção refaz o pedido com a capacidade', async () => {
    hosted();
    const client = engine({ boot: (_method, params) => (params.capabilityId ? bootAnswered : bootClarify) });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quero ver os riscos e as entregas{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(within(card).getByText('Preciso de uma escolha')).toBeInTheDocument();
    const options = within(card)
      .getAllByRole('button')
      .filter((button) => !/Fechar|Abrir/.test(button.textContent ?? ''));
    expect(options.length).toBeGreaterThanOrEqual(2);

    await userEvent.click(options[0]!);

    await waitFor(() => expect(bootCalls(client)).toHaveLength(2));
    expect(bootCalls(client)[1]![1]).toMatchObject({
      projectId: 'p-1',
      text: 'Quero ver os riscos e as entregas',
      capabilityId: expect.any(String)
    });
  });

  it('se o motor não responde ao Boot, o pedido segue para a tela como sempre seguiu', async () => {
    hosted();
    renderHome({
      picker: withProject,
      client: engine({
        boot: () => {
          throw new Error('motor fora');
        }
      })
    });

    await userEvent.type(field(), 'Como funciona a autenticação?{Enter}');

    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/agentes'));
    expect(screen.getByTestId('handoff')).toHaveTextContent('Como funciona a autenticação?');
  });

  it('com um pedido em preparo o envio espera: um segundo Enter não cria outro Boot', async () => {
    hosted();
    const base = engine({ boot: () => bootAnswered });
    let release: () => void = () => undefined;
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    const client = {
      ...base,
      request: vi.fn(async (method: string, params: Record<string, unknown>, schema: never) => {
        if (method === 'boot.start') await gate;
        return base.request(method as never, params, schema);
      })
    } as unknown as EngineClient;
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');
    // Enquanto o pedido roda, o botão de enviar vira o de parar: não há como mandar outro por ele.
    expect(await screen.findByRole('button', { name: 'Parar' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Enviar' })).not.toBeInTheDocument();
    await userEvent.keyboard('{Enter}');
    release();

    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(bootCalls(client)).toHaveLength(1);
  });

  it('se a escolha de uma opção falha, a tela diz que não deu certo em vez de sumir com o cartão', async () => {
    hosted();
    const client = engine({
      boot: (_method, params) => {
        if (params.capabilityId) throw new Error('motor fora');
        return bootClarify;
      }
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quero ver os riscos e as entregas{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    const option = within(card)
      .getAllByRole('button')
      .find((button) => !/Fechar|Abrir/.test(button.textContent ?? ''))!;
    await userEvent.click(option);

    expect(await screen.findByText(/motor fora|não conseguiu preparar/i)).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Resultado do preparo do pedido' })).not.toBeInTheDocument();
  });

  it('o resultado é a vez do Spock na conversa, antes do campo, e a mensagem dele não repete o botão', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootAnswered }) });
    await openProject();

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    const timeline = await screen.findByRole('list', { name: 'Conversa deste projeto' });
    const card = await within(timeline).findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(within(timeline).getByText('Quais tecnologias o projeto usa?')).toBeInTheDocument();
    expect(within(timeline).queryByRole('button', { name: 'Ver resultado' })).not.toBeInTheDocument();
    // A manchete fica no cartão e não se repete na mensagem que o precede.
    const headline = bootAnswered.boot.result?.headline ?? '';
    expect(headline).not.toBe('');
    expect(within(card).getAllByText(headline).length).toBeGreaterThan(0);
    expect(
      within(timeline)
        .getAllByText(headline)
        .filter((element) => !card.contains(element))
    ).toHaveLength(0);
    // A conversa vem antes do campo: o campo fica no fim, como numa conversa.
    expect(timeline.compareDocumentPosition(field()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();

    // Fechar o resultado deixa a mensagem, que volta a oferecer abri-lo.
    await userEvent.click(within(card).getByRole('button', { name: /Fechar/ }));
    expect(screen.queryByRole('region', { name: 'Resultado do preparo do pedido' })).not.toBeInTheDocument();
    expect(await within(timeline).findByRole('button', { name: 'Ver resultado' })).toBeInTheDocument();
    // Sem o cartão, a manchete volta para a mensagem, que é o que sobra da resposta.
    expect(within(timeline).getByText(headline)).toBeInTheDocument();
  });

  it('enquanto o motor trabalha, a conversa mostra o que a pessoa pediu e o andamento', async () => {
    hosted();
    const base = engine({ boot: () => bootAnswered });
    let release: () => void = () => undefined;
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    const client = {
      ...base,
      request: vi.fn(async (method: string, params: Record<string, unknown>, schema: never) => {
        if (method === 'boot.start') await gate;
        return base.request(method as never, params, schema);
      })
    } as unknown as EngineClient;
    renderHome({ picker: withProject, client });
    await openProject();

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    const timeline = await screen.findByRole('list', { name: 'Conversa deste projeto' });
    expect(within(timeline).getByText('Quais tecnologias o projeto usa?')).toBeInTheDocument();
    expect(within(timeline).getByText('Entendendo o pedido…')).toBeInTheDocument();
    release();
    await within(timeline).findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(within(timeline).queryByText('Entendendo o pedido…')).not.toBeInTheDocument();
    // O pedido não aparece duas vezes: a mensagem guardada substitui a que esperava.
    expect(within(timeline).getAllByText('Quais tecnologias o projeto usa?')).toHaveLength(1);
  });

  it('se o motor falha, o aviso também fica na conversa', async () => {
    hosted();
    renderHome({
      picker: withProject,
      client: engine({
        boot: () => {
          throw new Error('motor fora');
        }
      })
    });
    await openProject();

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    const timeline = await screen.findByRole('list', { name: 'Conversa deste projeto' });
    expect(await within(timeline).findByText(/motor fora|não conseguiu preparar/i)).toBeInTheDocument();
    expect(within(timeline).getByRole('link', { name: 'Diagnóstico' })).toBeInTheDocument();
  });

  it('o resultado do Boot não tem violações estruturais de acessibilidade', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootProject }) });
    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    await expectNoA11yViolations(document.body);
  });
});

describe('Início · pedidos recentes e Retomar', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  async function openProject() {
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }
  // Os pedidos recentes moram no painel de histórico: abre uma vez e devolve o bloco.
  const openHistory = async () => {
    if (!screen.queryByRole('button', { name: 'Fechar as conversas' }))
      await userEvent.click(await screen.findByRole('button', { name: 'Conversas' }));
    const summary = await screen.findByText('Pedidos anteriores e atividades');
    if (!summary.closest('details')?.hasAttribute('open')) await userEvent.click(summary);
  };
  const region = async () => {
    await openHistory();
    return screen.findByRole('region', { name: 'Pedidos recentes' });
  };
  const card = () => screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

  /** A lista do contrato com os três tipos de linha: o que a queda deixou no meio, o que já foi recuperado e o concluído. */
  const mixedList = () => {
    const [clarify, handoff, answered, prepared] = bootList.boots;
    return bootListSchema.parse({
      boots: [
        { ...clarify, state: 'interrupted', outcome: null, headline: 'Revisar os riscos do projeto', resumable: true },
        {
          ...handoff,
          state: 'interrupted',
          outcome: null,
          headline: 'Configurar o ambiente',
          recoveredByBootId: 'boot-00000000000a'
        },
        answered,
        { ...prepared, mode: 'recovery', recoversBootId: 'boot-000000000001' }
      ]
    });
  };

  const resumed = { boot: { ...bootAnswered.boot, mode: 'recovery', recoversBootId: 'boot-000000000001' } };
  const calls = (client: EngineClient, method: string) =>
    vi.mocked(client.request).mock.calls.filter(([called]) => called === method);
  const bootActions = (client: EngineClient) =>
    vi
      .mocked(client.request)
      .mock.calls.filter(([method]) => String(method).startsWith('boot.') && method !== 'boot.list');

  it('lista os pedidos do projeto com o resultado, o horário e o aviso de recuperação', async () => {
    hosted();
    const client = engine({ bootList: mixedList });
    renderHome({ picker: withProject, client });
    await openProject();

    const section = await region();
    const rows = within(within(section).getByRole('list', { name: 'Últimos pedidos do projeto' })).getAllByRole(
      'listitem'
    );
    expect(rows).toHaveLength(4);
    expect(calls(client, 'boot.list')[0]![1]).toEqual({ projectId: 'p-1' });
    expect(within(rows[0]!).getByText('Revisar os riscos do projeto')).toBeInTheDocument();
    expect(within(rows[0]!).getByText('Interrompido')).toBeInTheDocument();
    expect(within(rows[0]!).getByText(/\d{2}:\d{2}/)).toBeInTheDocument();
    expect(within(rows[1]!).getByText(/recuperado/)).toBeInTheDocument();
    expect(within(rows[2]!).getByText('Consultado')).toBeInTheDocument();
    expect(within(rows[3]!).getByText(/recupera outro/)).toBeInTheDocument();
    expect(within(rows[3]!).getByText('Preparado')).toBeInTheDocument();
  });

  it('o interrompido sem manchete mostra o pedido, e sem plano não oferece Retomar', async () => {
    hosted();
    const [base] = bootList.boots;
    const list = () =>
      bootListSchema.parse({
        boots: [
          {
            ...base,
            id: 'boot-00000000000b',
            state: 'interrupted',
            outcome: null,
            headline: null,
            objective: 'Quais riscos o projeto tem?',
            resumable: true
          },
          {
            ...base,
            id: 'boot-00000000000c',
            state: 'interrupted',
            outcome: null,
            headline: null,
            objective: 'Corrigir o bug do frete',
            resumable: false
          }
        ]
      });
    renderHome({ picker: withProject, client: engine({ bootList: list }) });
    await openProject();

    const section = await region();
    expect(within(section).getByText('Quais riscos o projeto tem?')).toBeInTheDocument();
    expect(within(section).getByText('Corrigir o bug do frete')).toBeInTheDocument();
    expect(within(section).getAllByRole('button', { name: /^Retomar/ })).toHaveLength(1);
    expect(within(section).getByRole('button', { name: 'Retomar: Quais riscos o projeto tem?' })).toBeInTheDocument();
  });

  it('Retomar só aparece no interrompido que ainda não foi recuperado', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ bootList: mixedList }) });
    await openProject();

    const section = await region();
    const buttons = within(section).getAllByRole('button', { name: /^Retomar/ });
    expect(buttons).toHaveLength(1);
    expect(buttons[0]).toHaveAccessibleName('Retomar: Revisar os riscos do projeto');
  });

  it('Retomar pede ao motor o projeto e o Boot certos e mostra o resultado no mesmo cartão', async () => {
    hosted();
    let list = mixedList();
    const client = engine({
      bootList: () => list,
      boot: (method) => {
        if (method !== 'boot.resume') throw new Error(`inesperado: ${method}`);
        list = bootListSchema.parse({
          boots: [
            { ...list.boots[0], recoveredByBootId: 'boot-0000000000bb', resumable: false },
            ...list.boots.slice(1)
          ]
        });
        return resumed;
      }
    });
    renderHome({ picker: withProject, client });
    await openProject();

    await openHistory();
    await userEvent.click(await screen.findByRole('button', { name: 'Retomar: Revisar os riscos do projeto' }));

    expect(within(await card()).getByText('Consultado')).toBeInTheDocument();
    expect(bootActions(client)).toEqual([
      ['boot.resume', expect.objectContaining({ projectId: 'p-1', bootId: 'boot-000000000001' }), expect.anything()]
    ]);
    await waitFor(() => expect(calls(client, 'boot.list')).toHaveLength(2));
    await waitFor(() => expect(screen.queryByRole('button', { name: /^Retomar/ })).not.toBeInTheDocument());
    expect(await region()).toBeInTheDocument();
  });

  it('Retomar pede ao motor o turno na conversa aberta e mostra Retomada na timeline', async () => {
    hosted();
    let list = mixedList();
    const client = engine({
      bootList: () => list,
      boot: (method) => {
        if (method !== 'boot.resume') throw new Error(`inesperado: ${method}`);
        list = bootListSchema.parse({
          boots: [{ ...list.boots[0], recoveredByBootId: resumed.boot.id, resumable: false }, ...list.boots.slice(1)]
        });
        return resumed;
      }
    });
    renderHome({ picker: withProject, client });
    await openProject();

    await openHistory();
    await userEvent.click(await screen.findByRole('button', { name: 'Retomar: Revisar os riscos do projeto' }));
    await card();

    const timeline = await screen.findByRole('list', { name: 'Conversa deste projeto' });
    expect(within(timeline).getByTestId('turn-relation')).toHaveTextContent('Retomada');
    // Quem grava o turno é o motor: a interface só informa a conversa e não acrescenta mensagem nenhuma.
    const calls = vi.mocked(client.request).mock.calls;
    expect(calls.find(([method]) => method === 'boot.resume')?.[1]).toMatchObject({
      projectId: 'p-1',
      bootId: expect.any(String),
      sessionId: 'workspace'
    });
    expect(
      calls.some(([method, params]) => method === 'workspace.session.append' && 'messages' in (params as object))
    ).toBe(false);
  });

  it('uma linha concluída abre o detalhe no mesmo cartão', async () => {
    hosted();
    const client = engine({ bootList: mixedList, boot: () => bootAnswered });
    renderHome({ picker: withProject, client });
    await openProject();

    await openHistory();
    await userEvent.click(await screen.findByRole('button', { name: /^Abrir: 3 tecnologias no projeto\./ }));

    expect(within(await card()).getByText('Consultado')).toBeInTheDocument();
    expect(bootActions(client)).toEqual([
      ['boot.detail', { projectId: 'p-1', bootId: 'boot-000000000003' }, expect.anything()]
    ]);
  });

  it('com um Boot em preparo o Retomar espera e um segundo clique não cria outro', async () => {
    hosted();
    const base = engine({ bootList: mixedList, boot: () => resumed });
    let release: () => void = () => undefined;
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    const client = {
      ...base,
      request: vi.fn(async (method: string, params: Record<string, unknown>, schema: never) => {
        if (method === 'boot.resume') await gate;
        return base.request(method as never, params, schema);
      })
    } as unknown as EngineClient;
    renderHome({ picker: withProject, client });
    await openProject();

    await openHistory();
    await userEvent.click(await screen.findByRole('button', { name: /^Retomar/ }));
    await screen.findByText('Retomando o pedido…');
    await openHistory();
    expect(screen.getByRole('button', { name: /^Retomar/ })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: /^Retomar/ }));
    release();

    await card();
    expect(bootActions(client)).toHaveLength(1);
  });

  it('se o motor falha ao retomar, avisa e o bloco continua na tela', async () => {
    hosted();
    const client = engine({
      bootList: mixedList,
      boot: () => {
        throw new Error('motor fora');
      }
    });
    renderHome({ picker: withProject, client });
    await openProject();

    await openHistory();
    await userEvent.click(await screen.findByRole('button', { name: /^Retomar/ }));

    expect(await screen.findByText('O Spock não conseguiu retomar este pedido.')).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'Diagnóstico' })).toHaveAttribute(
      'href',
      '/configuracoes/diagnostico'
    );
    expect(await region()).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /^Retomar/ })).toBeEnabled();
  });

  it('se a lista não carrega, avisa e deixa tentar de novo', async () => {
    hosted();
    let broken = true;
    const client = engine({
      bootList: () => {
        if (broken) throw new Error('motor fora');
        return mixedList();
      }
    });
    renderHome({ picker: withProject, client });
    await openProject();

    const section = await region();
    expect(await within(section).findByRole('alert')).toHaveTextContent(
      'O Spock não conseguiu buscar os últimos pedidos.'
    );
    broken = false;
    await userEvent.click(within(section).getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByRole('list', { name: 'Últimos pedidos do projeto' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('sem nenhum Boot o bloco não aparece', async () => {
    hosted();
    const client = engine({});
    renderHome({ picker: withProject, client });
    await openProject();
    await openHistory();

    await waitFor(() => expect(calls(client, 'boot.list')).toHaveLength(1));
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Pedidos recentes' })).not.toBeInTheDocument());
  });

  it('sem projeto selecionado não pergunta nada ao motor e o bloco não aparece', async () => {
    hosted();
    const client = engine({ bootList: mixedList });
    renderHome({ client });
    await screen.findByRole('heading', { level: 1 });

    expect(calls(client, 'boot.list')).toHaveLength(0);
    expect(screen.queryByRole('region', { name: 'Pedidos recentes' })).not.toBeInTheDocument();
  });

  it('fora do aplicativo (sem o motor) não pergunta nada ao motor', async () => {
    const client = engine({ bootList: mixedList });
    renderHome({ picker: withProject, client });
    await openProject();
    await screen.findByRole('heading', { level: 1 });

    expect(calls(client, 'boot.list')).toHaveLength(0);
    expect(screen.queryByRole('region', { name: 'Pedidos recentes' })).not.toBeInTheDocument();
  });

  it('a lista de pedidos recentes não tem violações estruturais de acessibilidade', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ bootList: mixedList }) });
    await openProject();
    await region();

    await expectNoA11yViolations(document.body);
  });
});

describe('Início · a conversa continua de pé quando a pessoa vai configurar e volta', () => {
  const project = { projectId: 'p-000000000001', displayName: 'loja-api', rootPath: 'C:/dev/loja-api' };
  const recent = { ...project, lastOpenedAt: '2026-12-01T10:00:00Z' };
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
  const REQUEST = 'Liste as tarefas abertas do projeto';

  const blocked = {
    ...bootAnswered,
    boot: {
      ...bootAnswered.boot,
      request: REQUEST,
      intent: { ...bootAnswered.boot.intent, capabilityId: 'management.open_items' },
      result: {
        ...bootAnswered.boot.result,
        outcome: 'needsInput',
        headline: 'Entendi: Tarefas abertas. Mas não dá para continuar ainda.',
        route: '/integracoes',
        routeLabel: 'Abrir Serviços',
        nextStep: 'Conecte e vincule o GitHub ou o Jira ao projeto e peça de novo.'
      }
    }
  };

  /** O motor: o pedido para até a conexão existir; `connected.value` liga o Jira, como se a pessoa o tivesse configurado. */
  function setup() {
    const connected = { value: false };
    const client = engine({
      boot: (method) => {
        if (method === 'boot.capabilities') {
          const capabilities = bootCapabilities.capabilities.map((capability) =>
            capability.id === 'management.open_items'
              ? { ...capability, availability: connected.value ? 'available' : 'dependsOnIntegration' }
              : capability
          );
          return { ...bootCapabilities, capabilities };
        }
        return connected.value ? bootAnswered : blocked;
      }
    });
    return { client, connected, conversations: createConversationStore() };
  }

  // A Home de quem voltou: o projeto continua escolhido e a conversa guardada é a mesma.
  const restorable = {
    ...withProject,
    recents: vi.fn().mockResolvedValue([{ ...recent, id: 'r-1', available: true }]),
    openRecent: vi.fn().mockResolvedValue(project)
  };
  const back = (options: ReturnType<typeof setup>) => ({
    picker: restorable,
    client: options.client,
    conversations: options.conversations,
    restoreLast: true
  });

  const starts = (client: EngineClient) =>
    vi.mocked(client.request).mock.calls.filter(([method]) => method === 'boot.start');

  async function askAndBlock(options: ReturnType<typeof setup>) {
    const view = renderHome({ picker: withProject, client: options.client, conversations: options.conversations });
    await userEvent.type(field(), `${REQUEST}{Enter}`);
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    return view;
  }

  it('um pedido que parou por falta de conexão fica esperando e quem sai para configurar ganha o caminho de volta', async () => {
    hosted();
    const options = setup();
    await askAndBlock(options);

    expect(
      await screen.findByText(/O Spock retoma .* sozinho quando o Jira ou o GitHub estiver conectado/)
    ).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Abrir Serviços' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/integracoes');
    expect(screen.getByTestId('return')).toHaveTextContent('a conversa');
  });

  it('ao voltar com a conexão pronta, o Spock refaz o pedido sozinho, sem a pessoa escrever de novo', async () => {
    hosted();
    const options = setup();
    const first = await askAndBlock(options);
    first.unmount();

    options.connected.value = true;
    renderHome({ ...back(options) });

    await waitFor(() => expect(starts(options.client)).toHaveLength(2));
    expect(starts(options.client)[1]![1]).toMatchObject({ text: REQUEST, capabilityId: 'management.open_items' });
    expect(await screen.findByRole('heading', { name: '3 tecnologias no projeto.' })).toBeVisible();
    expect(screen.queryByText(/O Spock retoma/)).not.toBeInTheDocument();
  });

  it('enquanto a conexão não existe, voltar à Home não refaz o pedido e a espera continua à vista', async () => {
    hosted();
    const options = setup();
    const first = await askAndBlock(options);
    first.unmount();

    renderHome({ ...back(options) });

    expect(await screen.findByText(/O Spock retoma .* sozinho/)).toBeVisible();
    expect(screen.getByRole('region', { name: 'Resultado do preparo do pedido' })).toBeVisible();
    expect(starts(options.client)).toHaveLength(1);
  });

  it('"Já conectei, tentar agora" confere com o motor e diz quando ainda não está pronto', async () => {
    hosted();
    const options = setup();
    await askAndBlock(options);

    await userEvent.click(await screen.findByRole('button', { name: 'Já conectei, tentar agora' }));
    expect(await screen.findByText(/Ainda não está pronto/)).toBeVisible();
    expect(starts(options.client)).toHaveLength(1);

    options.connected.value = true;
    await userEvent.click(screen.getByRole('button', { name: 'Já conectei, tentar agora' }));
    await waitFor(() => expect(starts(options.client)).toHaveLength(2));
  });

  it('"Não retomar" desiste da espera: nem agora nem quando a conexão aparecer', async () => {
    hosted();
    const options = setup();
    const first = await askAndBlock(options);

    await userEvent.click(await screen.findByRole('button', { name: 'Não retomar' }));
    expect(screen.queryByText(/O Spock retoma/)).not.toBeInTheDocument();
    first.unmount();

    options.connected.value = true;
    renderHome({ ...back(options) });
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    expect(starts(options.client)).toHaveLength(1);
  });

  it('uma espera de antes de abrir o aplicativo não retoma sozinha: espera a pessoa pedir', async () => {
    hosted();
    window.localStorage.setItem(
      'spock.home.awaiting',
      JSON.stringify({
        [project.projectId]: {
          text: REQUEST,
          capabilityId: 'management.open_items',
          bootId: 'boot-antigo',
          blocker: 'integration',
          since: Date.now() - 60 * 60 * 1000
        }
      })
    );
    const options = setup();
    options.connected.value = true;
    renderHome({ ...back(options) });

    expect(await screen.findByText(/ficou esperando/)).toBeVisible();
    expect(starts(options.client)).toHaveLength(0);

    await userEvent.click(screen.getByRole('button', { name: 'Já conectei, tentar agora' }));
    await waitFor(() => expect(starts(options.client)).toHaveLength(1));
  });

  it('o resultado e o rascunho ainda estão lá quando a pessoa sai da Home e volta', async () => {
    hosted();
    const options = setup();
    options.connected.value = true;
    const port: ProjectPickerPort = {
      pick: vi.fn().mockResolvedValue(project),
      recents: vi.fn().mockResolvedValue([])
    };

    // O projeto escolhido e a conversa ficam acima das telas, como no aplicativo: só a Home sai e entra.
    function Toggle() {
      const [open, setOpen] = useState(true);
      return (
        <>
          <button type="button" onClick={() => setOpen((value) => !value)}>
            alternar
          </button>
          {open ? <HomePage client={options.client} /> : null}
        </>
      );
    }
    render(
      <AppProviders>
        <ProjectSelectionProvider picker={port}>
          <ConversationProvider store={options.conversations}>
            <MemoryRouter>
              <Toggle />
            </MemoryRouter>
          </ConversationProvider>
        </ProjectSelectionProvider>
      </AppProviders>
    );

    await userEvent.type(field(), `${REQUEST}{Enter}`);
    await screen.findByRole('heading', { name: '3 tecnologias no projeto.' });
    await userEvent.type(field(), 'Agora quero ver os riscos');

    await userEvent.click(screen.getByRole('button', { name: 'alternar' }));
    expect(screen.queryByRole('textbox', { name: 'O que você deseja fazer?' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'alternar' }));

    expect(await screen.findByRole('heading', { name: '3 tecnologias no projeto.' })).toBeVisible();
    expect(field()).toHaveValue('Agora quero ver os riscos');
  });
});

describe('Início · o andamento do pedido é o que o motor confirma', () => {
  const project = { projectId: 'p-000000000001', displayName: 'loja-api', rootPath: 'C:/dev/loja-api' };
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([]) };
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });

  /** Um motor em que o pedido só responde quando o teste manda, e que deixa o teste publicar eventos no canal dele. */
  function slowEngine() {
    const client = engine({ boot: () => bootAnswered });
    const base = client.request;
    let release: () => void = () => undefined;
    const gate = new Promise<void>((resolve) => (release = resolve));
    let progressId = '';
    let listener: ((event: unknown) => void) | null = null;
    client.request = vi.fn(async (method, params, schema) => {
      if (method === 'boot.start') {
        progressId = String(params.progressId);
        await gate;
      }
      return base(method, params, schema);
    }) as EngineClient['request'];
    client.onEvent = vi.fn(async (handler) => {
      listener = handler as (event: unknown) => void;
      return () => undefined;
    });
    let seq = 0;
    const publish = (type: string, data: Record<string, unknown>) =>
      act(() => listener?.({ v: 1, kind: 'event', runId: progressId, type, seq: (seq += 1), data }));
    return { client, release, publish, progressId: () => progressId };
  }

  const step = (id: string, title: string, status: string) => ({ id, title, kind: 'check', status, summary: '' });

  it('mostra as fases e os passos na ordem em que o motor os confirma', async () => {
    hosted();
    const fake = slowEngine();
    renderHome({ picker: withProject, client: fake.client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');
    await screen.findByText('Entendendo o pedido…');
    expect(screen.queryByRole('list', { name: 'Andamento do pedido' })).not.toBeInTheDocument();

    await fake.publish('boot.plan', {
      bootId: 'b-1',
      steps: [
        step('context', 'Reunir o contexto do projeto', 'pending'),
        step('overview', 'Consultar o resumo', 'pending')
      ]
    });
    await fake.publish('boot.state', { bootId: 'b-1', state: 'executing', stepId: null, note: '' });
    await fake.publish('boot.step', { bootId: 'b-1', ...step('context', 'Reunir o contexto do projeto', 'running') });

    const list = await screen.findByRole('list', { name: 'Andamento do pedido' });
    expect(screen.getByText('Executando os passos…')).toBeVisible();
    expect(
      within(list)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual(['Reunir o contexto do projetoem andamento', 'Consultar o resumoaguardando']);

    await fake.publish('boot.step', { bootId: 'b-1', ...step('context', 'Reunir o contexto do projeto', 'completed') });
    expect(within(list).getByText('Reunir o contexto do projeto').closest('li')).toHaveTextContent('feito');

    fake.release();
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(screen.queryByRole('list', { name: 'Andamento do pedido' })).not.toBeInTheDocument();
  });

  it('pede o andamento no canal do próprio pedido e ignora o de outro', async () => {
    hosted();
    const fake = slowEngine();
    renderHome({ picker: withProject, client: fake.client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');
    await screen.findByText('Entendendo o pedido…');
    expect(fake.progressId()).toMatch(/^home-/);

    // Um evento de outro canal não mexe neste pedido.
    await act(async () => {
      const handler = vi.mocked(fake.client.onEvent).mock.calls[0]![0];
      handler({
        v: 1,
        kind: 'event',
        runId: 'outro-pedido',
        type: 'boot.plan',
        seq: 1,
        data: { bootId: 'b-9', steps: [step('x', 'Passo de outro pedido', 'running')] }
      });
    });
    expect(screen.queryByText('Passo de outro pedido')).not.toBeInTheDocument();
    fake.release();
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
  });

  it('sem como escutar o andamento, o pedido segue e o resultado vem igual', async () => {
    hosted();
    const client = engine({ boot: () => bootAnswered });
    client.onEvent = vi.fn().mockRejectedValue(new Error('sem canal de eventos'));
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    expect(await screen.findByRole('region', { name: 'Resultado do preparo do pedido' })).toBeVisible();
  });
});

describe('Início · conversa com o modelo (ADR-0020)', () => {
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  const calls = (client: EngineClient, method: string) =>
    vi.mocked(client.request).mock.calls.filter(([called]) => called === method);
  const answeredTurn = (answer: string, tools: unknown[] = []) => ({
    turn: {
      state: 'answered',
      answer,
      tools,
      model: 'gpt-teste',
      inputTokens: 120,
      outputTokens: 40,
      errorCode: null,
      limited: false
    }
  });
  const sessionAfter = (question: string, answer: string) => [
    { id: 'msg-000000000001', role: 'user', text: question, bootId: null, at: '2026-12-15T12:00:00Z' },
    { id: 'msg-000000000002', role: 'assistant', text: answer, bootId: null, at: '2026-12-15T12:00:01Z' }
  ];

  it('com modelo, texto livre vira turno de conversa e a resposta do modelo fica na conversa, sem Boot', async () => {
    hosted();
    let answered = false;
    const question = 'O que mudou no projeto esta semana?';
    const answer = 'Entraram 3 execuções e nenhuma falhou.';
    const client = engine({
      model: true,
      conversation: () => {
        answered = true;
        return answeredTurn(answer, [
          {
            capabilityId: 'platform.runs',
            name: 'Execuções',
            status: 'completed',
            headline: '3 execuções.',
            errorCode: null
          }
        ]);
      },
      sessionMessages: () => (answered ? sessionAfter(question, answer) : [])
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), `${question}{Enter}`);

    expect(await screen.findByText(answer)).toBeInTheDocument();
    expect(calls(client, 'conversation.turn')[0]![1]).toMatchObject({ projectId: 'p-1', text: question });
    expect(calls(client, 'boot.start')).toHaveLength(0);
    // A explicação do turno fica recolhida e diz o que foi lido e com qual modelo.
    const summary = screen.getByText('Ver como o Spock chegou nisso');
    expect(summary.closest('details')).not.toHaveAttribute('open');
    expect(screen.getByText(/Modelo gpt-teste/)).toBeInTheDocument();
  });

  it('o texto do modelo aparece enquanto ele escreve e some quando ele para para ler dados', async () => {
    hosted();
    let release: () => void = () => undefined;
    const gate = new Promise<void>((resolve) => (release = resolve));
    let progressId = '';
    let listener: ((event: unknown) => void) | null = null;
    const answer = 'Entraram 3 execuções.';
    let answered = false;
    const client = engine({
      model: true,
      conversation: () => {
        answered = true;
        return answeredTurn(answer);
      },
      sessionMessages: () => (answered ? sessionAfter('O que mudou no projeto?', answer) : [])
    });
    const base = client.request;
    client.request = vi.fn(async (method, params, schema) => {
      if (method === 'conversation.turn') {
        progressId = String(params.progressId);
        await gate;
      }
      return base(method, params, schema);
    }) as EngineClient['request'];
    client.onEvent = vi.fn(async (handler) => {
      listener = handler as (event: unknown) => void;
      return () => undefined;
    });
    let seq = 0;
    const publish = (type: string, data: Record<string, unknown>) =>
      act(() => listener?.({ v: 1, kind: 'event', runId: progressId, type, seq: (seq += 1), data }));
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'O que mudou no projeto?{Enter}');
    await screen.findByText('Pensando no pedido…');
    await publish('conversation.text', { text: 'Vou olhar as ' });
    expect(screen.getByTestId('conversation-preview')).toHaveTextContent('Vou olhar as');
    // O texto parcial não entra na região anunciada: o leitor de tela ouviria cada pedaço.
    expect(screen.getByText('Pensando no pedido…').closest('[role="status"]')).not.toHaveTextContent('Vou olhar as');

    await publish('conversation.state', { stage: 'tool' });
    expect(screen.queryByTestId('conversation-preview')).not.toBeInTheDocument();
    await publish('conversation.state', { stage: 'thinking' });
    await publish('conversation.text', { text: 'Entraram 3 ' });
    expect(screen.getByTestId('conversation-preview')).toHaveTextContent('Entraram 3');

    release();
    expect(await screen.findByText(answer)).toBeInTheDocument();
    expect(screen.queryByTestId('conversation-preview')).not.toBeInTheDocument();
  });

  it('Parar interrompe o turno pelo mesmo canal do andamento, e o Boot não responde no lugar', async () => {
    hosted();
    let stop: () => void = () => undefined;
    const stopped = new Promise<void>((resolve) => (stop = resolve));
    let progressId = '';
    const client = engine({ model: true, boot: () => bootAnswered });
    const base = client.request;
    client.request = vi.fn(async (method, params, schema) => {
      if (method === 'conversation.turn') {
        progressId = String(params.progressId);
        await stopped;
        return schema.parse({ turn: { ...answeredTurn('').turn, state: 'cancelled', answer: null } });
      }
      if (method === 'progress.cancel') {
        stop();
        return schema.parse({ cancelled: params.progressId === progressId });
      }
      return base(method, params, schema);
    }) as EngineClient['request'];
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Explique a arquitetura inteira{Enter}');
    await userEvent.click(await screen.findByRole('button', { name: 'Parar' }));

    expect(await screen.findByText(/Você parou o pedido antes da resposta/)).toBeInTheDocument();
    expect(calls(client, 'progress.cancel')[0]![1]).toEqual({ progressId });
    expect(screen.getByText('Explique a arquitetura inteira')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Parar' })).not.toBeInTheDocument();
    expect(calls(client, 'boot.start')).toHaveLength(0);
  });

  it('Parar que chega tarde diz que o pedido já estava terminando', async () => {
    hosted();
    let release: () => void = () => undefined;
    const gate = new Promise<void>((resolve) => (release = resolve));
    const client = engine({ model: true, conversation: () => answeredTurn('Pronto.') });
    const base = client.request;
    client.request = vi.fn(async (method, params, schema) => {
      if (method === 'conversation.turn') await gate;
      if (method === 'progress.cancel') return schema.parse({ cancelled: false });
      return base(method, params, schema);
    }) as EngineClient['request'];
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'O que mudou?{Enter}');
    await userEvent.click(await screen.findByRole('button', { name: 'Parar' }));

    expect(await screen.findByText('Não deu para parar: o pedido já estava terminando.')).toBeInTheDocument();
    release();
  });

  it('"minhas tarefas" pelo modelo abre o quadro já filtrado nas da pessoa', async () => {
    hosted();
    let answered = false;
    const question = 'Liste minhas tarefas abertas no Jira';
    const answer = 'Você tem 1 tarefa aberta em seu nome: APP-1.';
    const task = (key: string, assignees: string[]) => ({
      source: 'jira',
      key,
      title: `Tarefa ${key}`,
      type: 'Story',
      status: 'A fazer',
      statusCategory: 'todo',
      priority: null,
      url: `https://example.test/${key}`,
      updatedAt: '2026-12-08T10:00:00Z',
      assignees
    });
    const client = engine({
      model: true,
      openItems: {
        projectId: 'p-1',
        generatedAt: '2026-12-15T12:00:00Z',
        complete: true,
        total: 2,
        items: [task('APP-1', ['Ana Souza']), task('APP-2', ['Bruno Lima'])],
        limitations: [],
        viewers: ['Ana Souza']
      },
      conversation: () => {
        answered = true;
        return answeredTurn(answer, [
          {
            capabilityId: 'management.open_items',
            name: 'Tarefas abertas',
            status: 'completed',
            headline: '1 tarefa aberta em seu nome nas fontes do projeto.',
            errorCode: null,
            filters: { assignee: ['me'] }
          }
        ]);
      },
      sessionMessages: () => (answered ? sessionAfter(question, answer) : [])
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), `${question}{Enter}`);

    expect(await screen.findByRole('button', { name: 'Só minhas (1)' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: /Ver a tarefa APP-1/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Ver a tarefa APP-2/ })).not.toBeInTheDocument();
  });

  it('quando o modelo leu as tarefas, o quadro de tarefas aparece embaixo da resposta', async () => {
    hosted();
    let answered = false;
    const question = 'Liste minhas tarefas abertas no Jira';
    const answer = 'Você tem 1 tarefa aberta: APP-1.';
    const openItems = {
      projectId: 'p-1',
      generatedAt: '2026-12-15T12:00:00Z',
      complete: true,
      total: 1,
      items: [
        {
          source: 'jira',
          key: 'APP-1',
          title: 'Corrigir arredondamento',
          type: 'Story',
          status: 'A fazer',
          statusCategory: 'todo',
          priority: null,
          url: 'https://example.test/APP-1',
          updatedAt: '2026-12-08T10:00:00Z',
          assignees: []
        }
      ],
      limitations: []
    };
    const client = engine({
      model: true,
      openItems,
      conversation: () => {
        answered = true;
        return answeredTurn(answer, [
          {
            capabilityId: 'management.open_items',
            name: 'Tarefas abertas',
            status: 'completed',
            headline: '1 tarefa aberta.',
            errorCode: null
          }
        ]);
      },
      sessionMessages: () => (answered ? sessionAfter(question, answer) : [])
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), `${question}{Enter}`);

    expect(await screen.findByText(answer)).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: /Ver a tarefa APP-1/ })).toBeInTheDocument();
    expect(calls(client, 'boot.start')).toHaveLength(0);
  });

  it('sem modelo configurado, o pedido segue pelo Boot e o turno nem é pedido', async () => {
    hosted();
    const client = engine({ model: false, boot: () => bootAnswered, conversation: () => answeredTurn('não deveria') });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(calls(client, 'conversation.turn')).toHaveLength(0);
    expect(calls(client, 'boot.start')).toHaveLength(1);
  });

  it('quando o modelo falha, o Boot responde e a tela diz em uma linha que foi sem o modelo', async () => {
    hosted();
    const client = engine({
      model: true,
      boot: () => bootAnswered,
      conversation: () => ({
        turn: {
          state: 'failed',
          answer: null,
          tools: [],
          model: null,
          inputTokens: 0,
          outputTokens: 0,
          errorCode: 'MODEL_AUTH',
          limited: false
        }
      })
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?{Enter}');

    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(screen.getByText(/O modelo não respondeu \(MODEL_AUTH\)/)).toBeInTheDocument();
    expect(calls(client, 'boot.start')).toHaveLength(1);
  });
});

describe('Início · várias conversas por projeto', () => {
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  const turn = (answer: string) => ({
    turn: {
      state: 'answered',
      answer,
      tools: [],
      model: 'gpt-teste',
      inputTokens: 1,
      outputTokens: 1,
      errorCode: null,
      limited: false
    }
  });
  const calls = (client: EngineClient, method: string) =>
    vi.mocked(client.request).mock.calls.filter(([called]) => called === method);

  it('Nova conversa abre uma conversa vazia do projeto, e o próximo turno vai só para ela', async () => {
    hosted();
    let answered = false;
    const client = engine({
      model: true,
      conversation: () => {
        answered = true;
        return turn('Há 3 riscos.');
      },
      sessionMessages: () =>
        answered
          ? [
              { id: 'msg-000000000001', role: 'user', text: 'Quais riscos?', bootId: null, at: '2026-12-16T12:00:00Z' },
              {
                id: 'msg-000000000002',
                role: 'assistant',
                text: 'Há 3 riscos.',
                bootId: null,
                at: '2026-12-16T12:00:01Z'
              }
            ]
          : []
    });
    renderHome({ picker: withProject, client });

    await userEvent.type(field(), 'Quais riscos?{Enter}');
    expect(await screen.findByText('Há 3 riscos.')).toBeInTheDocument();
    expect(calls(client, 'conversation.turn')[0]![1]).not.toHaveProperty('sessionId');

    await userEvent.click(screen.getByRole('button', { name: 'Nova conversa' }));

    expect(calls(client, 'workspace.session.create')[0]![1]).toEqual({ projectId: 'p-1' });
    await waitFor(() => expect(screen.queryByText('Há 3 riscos.')).not.toBeInTheDocument());
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que vamos construir hoje?');
    expect(window.localStorage.getItem('spock.home.conversation.p-1')).toBe('ses-000000000001');

    await userEvent.type(field(), 'Por onde começo?{Enter}');
    await waitFor(() => expect(calls(client, 'conversation.turn')).toHaveLength(2));
    expect(calls(client, 'conversation.turn')[1]![1]).toMatchObject({ sessionId: 'ses-000000000001' });
  });

  it('numa conversa ainda vazia, Nova conversa não cria outra', async () => {
    hosted();
    const client = engine({});
    renderHome({ picker: withProject, client });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));

    await userEvent.click(await screen.findByRole('button', { name: 'Nova conversa' }));

    expect(calls(client, 'workspace.session.create')).toHaveLength(0);
  });
});

describe('Início · avisos junto do campo', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };

  it('sem modelo nem agente, e com as regras por preparar, os avisos ficam acima do campo com o caminho', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ model: false, agent: false, applied: false }) });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));

    const composer = screen.getByRole('form', { name: 'Pedido' });
    expect(await within(composer).findByText(/Nenhum modelo conectado/)).toBeInTheDocument();
    expect(within(composer).getByRole('link', { name: 'Configurar o modelo' })).toHaveAttribute(
      'href',
      '/conexoes/modelos'
    );
    expect(within(composer).getByText(/regras da IA deste projeto ainda não foram preparadas/)).toBeInTheDocument();
    expect(within(composer).getByRole('button', { name: 'Preparar agora' })).toBeInTheDocument();
    expect(within(composer).getByRole('link', { name: 'Escolher o que muda' })).toHaveAttribute('href', '/configurar');
  });

  it('"Preparar agora" lê o projeto pelo motor e mostra o que será gravado, sem gravar nada', async () => {
    hosted();
    const { client } = renderHome({ picker: withProject, client: engine({ model: true, applied: false }) });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));

    const composer = screen.getByRole('form', { name: 'Pedido' });
    await userEvent.click(await within(composer).findByRole('button', { name: 'Preparar agora' }));

    expect(await within(composer).findByText(/vai gravar 15 arquivos para Claude Code/)).toBeInTheDocument();
    expect(client.request).toHaveBeenCalledWith('project.discover', { projectId: 'p-1' }, expect.anything());
    expect(client.request).not.toHaveBeenCalledWith('harness.apply', expect.anything(), expect.anything());
  });

  describe('pedido que parou no ambiente por preparar', () => {
    const REQUEST = 'quais tecnologias o projeto usa?';
    const asked = (client: EngineClient) =>
      vi.mocked(client.request).mock.calls.filter(([method]) => method === 'boot.start');

    /** O motor lê o ambiente do projeto: antes de gravar ele está por preparar; depois, pronto. */
    function setupEnvironment() {
      const environment = { ready: false };
      const client = engine({
        model: true,
        applied: () => environment.ready,
        onApply: () => {
          environment.ready = true;
        },
        boot: () => bootAnswered
      });
      return { client, environment };
    }

    async function askAndWait(client: EngineClient) {
      renderHome({ picker: withProject, client });
      await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
      await userEvent.type(
        await screen.findByRole('textbox', { name: 'O que você deseja fazer?' }),
        `${REQUEST}{Enter}`
      );
      return screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    }

    it('"Preparar e continuar" lê o projeto, grava só ao confirmar e refaz o pedido sem a pessoa escrever de novo', async () => {
      hosted();
      const { client } = setupEnvironment();
      const card = await askAndWait(client);
      expect(asked(client)).toHaveLength(1);

      await userEvent.click(within(card).getByRole('button', { name: 'Preparar e continuar' }));
      const composer = screen.getByRole('form', { name: 'Pedido' });

      // Lê e mostra, sem gravar e sem refazer o pedido ainda.
      expect(await within(composer).findByText(/vai gravar 15 arquivos para Claude Code/)).toBeInTheDocument();
      expect(within(composer).getByText(/o seu pedido continua de onde parou/)).toBeInTheDocument();
      expect(client.request).not.toHaveBeenCalledWith('harness.apply', expect.anything(), expect.anything());
      expect(asked(client)).toHaveLength(1);

      await userEvent.click(within(composer).getByRole('button', { name: 'Gravar 15 arquivos' }));

      await waitFor(() => expect(asked(client)).toHaveLength(2));
      expect(client.request).toHaveBeenCalledWith(
        'harness.apply',
        expect.objectContaining({ projectId: 'p-1' }),
        expect.anything()
      );
      expect(asked(client)[1]![1]).toMatchObject({ projectId: 'p-1', text: REQUEST });
      // O pedido digitado ia livre; o refeito leva a atividade que o motor reconheceu na primeira vez.
      expect(asked(client)[0]![1]).not.toHaveProperty('capabilityId');
      expect(asked(client)[1]![1]).toMatchObject({ capabilityId: bootAnswered.boot.intent.capabilityId });
    });

    it('"Agora não" depois de ver os arquivos não grava nada e não refaz o pedido', async () => {
      hosted();
      const { client } = setupEnvironment();
      const card = await askAndWait(client);

      await userEvent.click(within(card).getByRole('button', { name: 'Preparar e continuar' }));
      const composer = screen.getByRole('form', { name: 'Pedido' });
      await userEvent.click(await within(composer).findByRole('button', { name: 'Agora não' }));

      expect(client.request).not.toHaveBeenCalledWith('harness.apply', expect.anything(), expect.anything());
      expect(asked(client)).toHaveLength(1);
      expect(screen.getByRole('region', { name: 'Resultado do preparo do pedido' })).toBeVisible();
    });

    it('fechar o resultado enquanto o preparo espera a confirmação não deixa o pedido voltar sozinho', async () => {
      hosted();
      const { client } = setupEnvironment();
      const card = await askAndWait(client);

      await userEvent.click(within(card).getByRole('button', { name: 'Preparar e continuar' }));
      const composer = screen.getByRole('form', { name: 'Pedido' });
      await within(composer).findByRole('button', { name: 'Gravar 15 arquivos' });
      await userEvent.click(within(card).getByRole('button', { name: /Fechar|Dispensar/ }));
      await userEvent.click(within(composer).getByRole('button', { name: 'Gravar 15 arquivos' }));

      await waitFor(() =>
        expect(client.request).toHaveBeenCalledWith('harness.apply', expect.anything(), expect.anything())
      );
      await new Promise((resolve) => setTimeout(resolve, 50));
      expect(asked(client)).toHaveLength(1);
    });
  });

  it('com modelo e regras prontos, nenhum aviso disputa espaço com a conversa', async () => {
    hosted();
    const { client } = renderHome({ picker: withProject, client: engine({ model: true, applied: true }) });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(client.request).toHaveBeenCalledWith('model.status', {}, expect.anything()));

    expect(screen.queryByText(/Nenhum modelo conectado/)).not.toBeInTheDocument();
    expect(screen.queryByText(/ainda não foram preparadas/)).not.toBeInTheDocument();
  });
});

/** O ciclo e o pedido da tarefa não se perdem ao fechar o aplicativo: voltam, se o motor ainda os conhece, sem nova ação da pessoa. */
describe('Início · o ciclo e o pedido da tarefa sobrevivem a fechar o aplicativo', () => {
  const NOW = Date.now();
  const restorable = {
    pick: vi.fn().mockResolvedValue(project),
    recents: vi.fn().mockResolvedValue([recent]),
    openRecent: vi.fn().mockResolvedValue(project)
  };
  const summary = (key: string, overrides: Record<string, unknown> = {}) => ({
    taskId: `tsk-${key}`,
    key,
    kind: 'feature',
    risk: 'low',
    status: 'open',
    currentStep: 'implementation',
    branch: null,
    pullRequest: null,
    requiredDone: 1,
    requiredTotal: 9,
    updatedAt: new Date(NOW - 60 * 60 * 1000).toISOString(),
    ...overrides
  });
  const plant = (namespace: string, value: unknown, savedAt = NOW) =>
    window.localStorage.setItem(`spock.home.${namespace}`, JSON.stringify({ 'p-1': { savedAt, value } }));
  const followedApp2 = { targets: [{ key: 'APP-2', blockedBy: null }], active: 'APP-2', runId: 'run-9' };
  const reopen = (client: EngineClient, conversations = createConversationStore()) =>
    renderHome({ picker: restorable, client, conversations, restoreLast: true });
  const listRead = (client: EngineClient) =>
    waitFor(() =>
      expect(client.request).toHaveBeenCalledWith('pipeline.task.list', { projectId: 'p-1' }, expect.anything())
    );
  /** O que a Home nunca pode fazer sozinha ao reabrir: criar ou iniciar nada no motor. */
  const writes = (client: EngineClient) =>
    vi
      .mocked(client.request)
      .mock.calls.map(([method]) => String(method))
      .filter((method) =>
        ['workflow.start', 'pipeline.task.open', 'boot.start', 'conversation.turn', 'harness.apply'].includes(method)
      );

  it('o ciclo que a pessoa acompanhava volta ao reabrir a Home, com a execução, sem iniciar nada', async () => {
    hosted();
    plant('cycle', followedApp2);
    const client = engine({ pipelineTasks: [summary('APP-2')] });

    reopen(client);

    expect(await screen.findByRole('heading', { name: 'Ciclo de APP-2' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Execução' })).toHaveAttribute('href', '/execucao/run-9');
    await listRead(client);
    expect(writes(client)).toEqual([]);
  });

  it('o ciclo guardado que o motor já não conhece é descartado, e não volta no uso seguinte', async () => {
    hosted();
    plant('cycle', followedApp2);
    const client = engine({ pipelineTasks: [summary('OUTRA-1', { status: 'done' })] });

    reopen(client);

    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Ciclo de APP-2' })).not.toBeInTheDocument());
    expect(window.localStorage.getItem('spock.home.cycle')).toBeNull();
  });

  it('se o motor não responde, o ciclo guardado fica como estava: sem leitura não há como saber que acabou', async () => {
    hosted();
    plant('cycle', followedApp2);

    reopen(engine({}));

    expect(await screen.findByRole('heading', { name: 'Ciclo de APP-2' })).toBeInTheDocument();
    await new Promise((resolve) => setTimeout(resolve, 30));
    expect(screen.getByRole('heading', { name: 'Ciclo de APP-2' })).toBeInTheDocument();
    expect(window.localStorage.getItem('spock.home.cycle')).not.toBeNull();
  });

  it('sem acompanhamento guardado, a tarefa em andamento no ciclo reabre sozinha na conversa, só com leitura', async () => {
    hosted();
    const client = engine({ pipelineTasks: [summary('APP-1', { status: 'done' }), summary('APP-3')] });

    reopen(client);

    expect(await screen.findByRole('heading', { name: 'Ciclo de APP-3' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Ciclo de APP-1' })).not.toBeInTheDocument();
    expect(writes(client)).toEqual([]);
  });

  it('nada em andamento (concluída ou parada há semanas), nada reabre', async () => {
    hosted();
    const stale = new Date(NOW - 30 * 24 * 60 * 60 * 1000).toISOString();
    const client = engine({
      pipelineTasks: [summary('APP-1', { status: 'done' }), summary('APP-4', { updatedAt: stale })]
    });

    reopen(client);
    await listRead(client);

    expect(screen.queryByRole('heading', { name: /^Ciclo de/ })).not.toBeInTheDocument();
  });

  it('o que a pessoa fechou de propósito não reabre sozinho, nem depois de fechar o aplicativo', async () => {
    hosted();
    const client = engine({ pipelineTasks: [summary('APP-3')] });
    const first = reopen(client);
    const card = await screen.findByRole('region', { name: 'Ciclo de APP-3' });

    await userEvent.click(within(card).getByRole('button', { name: 'Fechar' }));
    expect(screen.queryByRole('heading', { name: 'Ciclo de APP-3' })).not.toBeInTheDocument();
    first.unmount();

    const again = engine({ pipelineTasks: [summary('APP-3')] });
    reopen(again);
    await listRead(again);

    expect(screen.queryByRole('heading', { name: 'Ciclo de APP-3' })).not.toBeInTheDocument();
  });

  it('o ciclo de uma conversa não aparece em outra do mesmo projeto', async () => {
    hosted();
    plant('cycle', followedApp2);
    plant('cycle-owner', 'ses-de-outra-conversa');
    const client = engine({ pipelineTasks: [summary('APP-2')] });

    reopen(client);
    await listRead(client);

    expect(screen.queryByRole('heading', { name: 'Ciclo de APP-2' })).not.toBeInTheDocument();
    expect(window.localStorage.getItem('spock.home.cycle')).not.toBeNull();
  });

  it('o ciclo iniciado aqui fica ligado à conversa aberta e guardado para a próxima abertura', async () => {
    hosted();
    const client = await pickedTaskRequest();
    expect(JSON.parse(window.localStorage.getItem('spock.home.task-request')!)['p-1'].value).toMatchObject({
      goal: expect.stringContaining('APP-2')
    });

    await userEvent.click(screen.getByRole('button', { name: 'Iniciar pedido' }));
    await screen.findByRole('heading', { name: 'Ciclo de APP-2' });

    const stored = JSON.parse(window.localStorage.getItem('spock.home.cycle')!)['p-1'].value;
    expect(stored).toMatchObject({ active: 'APP-2' });
    expect(JSON.parse(window.localStorage.getItem('spock.home.cycle-owner')!)['p-1'].value).toBe('workspace');
    expect(window.localStorage.getItem('spock.home.task-request')).toBeNull();
    expect(startsOf(client)).toHaveLength(1);
  });

  it('o pedido da tarefa em preparo volta ao reabrir, e o vencido não', async () => {
    hosted();
    plant('task-request', { goal: 'Atuar na tarefa APP-2: Cobrar frete por região', taskType: 'Story' });

    const first = reopen(engine({}));
    expect(await screen.findByRole('region', { name: 'Pedido de engenharia' })).toBeInTheDocument();
    first.unmount();

    plant('task-request', { goal: 'Atuar na tarefa APP-2' }, NOW - 25 * 60 * 60 * 1000);
    const client = engine({});
    reopen(client);
    await listRead(client).catch(() => undefined);

    expect(screen.queryByRole('region', { name: 'Pedido de engenharia' })).not.toBeInTheDocument();
  });

  it('o que estava escrito no campo e não foi enviado volta, e enviar limpa', async () => {
    hosted();
    plant('draft', 'Liste as tarefas do sprint');

    reopen(engine({ boot: () => bootAnswered }));

    const field = await screen.findByRole('textbox', { name: 'O que você deseja fazer?' });
    expect(field).toHaveValue('Liste as tarefas do sprint');
    await userEvent.type(field, ' agora');
    expect(JSON.parse(window.localStorage.getItem('spock.home.draft')!)['p-1'].value).toBe(
      'Liste as tarefas do sprint agora'
    );
    await userEvent.type(field, '{Enter}');
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    expect(window.localStorage.getItem('spock.home.draft')).toBeNull();
  });

  it('guardado estragado não derruba a Home: ela abre limpa', async () => {
    hosted();
    window.localStorage.setItem('spock.home.cycle', '{{{');
    window.localStorage.setItem('spock.home.task-request', JSON.stringify({ 'p-1': { savedAt: NOW, value: [] } }));
    window.localStorage.setItem('spock.home.draft', JSON.stringify({ 'p-1': 7 }));

    reopen(engine({}));

    expect(await screen.findByRole('textbox', { name: 'O que você deseja fazer?' })).toHaveValue('');
    expect(screen.queryByRole('heading', { name: /^Ciclo de/ })).not.toBeInTheDocument();
  });
});

/** O motor refaz os avisos de ambiente a cada pedido; a conversa não os repete enquanto nada mudou. */
describe('Início · avisos que não se repetem', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };
  const restorable = { ...withProject, openRecent: vi.fn().mockResolvedValue(project) };
  const field = () => screen.getByRole('textbox', { name: 'O que você deseja fazer?' });
  const LIMIT = 'O Spock ainda não tem usuário nem organização: ele trabalha por projeto autorizado neste computador.';
  let counter = 0;
  const answeredWith = (problems: string[], outcome = 'answered') => {
    counter += 1;
    return {
      ...bootAnswered,
      boot: {
        ...bootAnswered.boot,
        id: `boot-novo-${counter}`,
        result: { ...bootAnswered.boot.result, outcome, problems }
      }
    };
  };

  async function ask(text: string) {
    await userEvent.clear(field());
    await userEvent.type(field(), `${text}{Enter}`);
  }

  it('a limitação dita no primeiro pedido fica recolhida no seguinte, e uma nova aparece à vista', async () => {
    hosted();
    const replies = [answeredWith([LIMIT]), answeredWith([LIMIT, 'Nenhum GitHub ou Jira vinculado.'])];
    renderHome({ picker: withProject, client: engine({ boot: () => replies.shift() ?? replies[0] }) });

    await ask('Quais tecnologias o projeto usa?');
    await screen.findByText('Problemas e limitações');
    expect(screen.getByText(LIMIT)).toBeVisible();

    await ask('E as tarefas abertas?');
    await screen.findByText('Limitações que já avisei nesta conversa (1)');

    expect(screen.getByText('Nenhum GitHub ou Jira vinculado.')).toBeVisible();
    expect(screen.getByText(LIMIT)).not.toBeVisible();
  });

  it('um pedido que parou mostra a limitação inteira, mesmo repetida', async () => {
    hosted();
    const replies = [answeredWith([LIMIT]), answeredWith([LIMIT], 'failed')];
    renderHome({ picker: withProject, client: engine({ boot: () => replies.shift() ?? replies[0] }) });

    await ask('Quais tecnologias o projeto usa?');
    await screen.findByText('Problemas e limitações');
    await ask('Tente de novo');

    await waitFor(() => expect(screen.getByText('Não deu certo')).toBeInTheDocument());
    expect(screen.getByText(LIMIT)).toBeVisible();
    expect(screen.queryByText(/Limitações que já avisei/)).not.toBeInTheDocument();
  });

  it('uma conversa nova ouve a limitação outra vez', async () => {
    hosted();
    const conversations = createConversationStore();
    const client = engine({ boot: () => answeredWith([LIMIT]) });
    const first = renderHome({ picker: withProject, client, conversations });
    await ask('Quais tecnologias o projeto usa?');
    await screen.findByText('Problemas e limitações');
    first.unmount();

    // Outra conversa do mesmo projeto: a memória é de cada conversa.
    window.localStorage.setItem('spock.home.conversation.p-1', 'ses-000000000001');
    renderHome({ picker: withProject, client: engine({ boot: () => answeredWith([LIMIT]) }), conversations });
    await ask('Quais tecnologias o projeto usa?');

    await screen.findByText('Problemas e limitações');
    expect(screen.queryByText(/Limitações que já avisei/)).not.toBeInTheDocument();
    expect(screen.getByText(LIMIT)).toBeVisible();
  });

  it('o aviso de "sem modelo" abre a conversa e, depois da primeira mensagem, fica só o chip', async () => {
    hosted();
    renderHome({
      picker: restorable,
      restoreLast: true,
      client: engine({ model: false, agent: false, boot: () => answeredWith([]) })
    });

    expect(await screen.findByText(/Nenhum modelo conectado/)).toBeVisible();
    expect(screen.getByText('Conectar um modelo')).toBeVisible();

    await ask('Quais tecnologias o projeto usa?');
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    expect(screen.queryByText(/Nenhum modelo conectado/)).not.toBeInTheDocument();
    expect(screen.getByText('Conectar um modelo')).toBeVisible();
  });

  it('a leitura de serviços que o modelo repete a cada resposta diz só "sem mudança" nas seguintes', async () => {
    hosted();
    const read = {
      capabilityId: 'connections.list',
      name: 'Serviços',
      status: 'completed',
      headline: '2 conexões: Jira conectado, GitHub conectado.',
      errorCode: null
    };
    const message = (id: string, role: string, text: string, tools: unknown[] = []) => ({
      id,
      role,
      text,
      bootId: null,
      at: '2026-12-17T12:00:00Z',
      tools
    });
    const client = engine({
      model: true,
      sessionMessages: () => [
        message('msg-000000000001', 'user', 'Como está o projeto?'),
        message('msg-000000000002', 'assistant', 'Tudo conectado.', [read]),
        message('msg-000000000003', 'user', 'E agora?'),
        message('msg-000000000004', 'assistant', 'Continua tudo conectado.', [read])
      ]
    });
    renderHome({ picker: restorable, restoreLast: true, client });

    expect(await screen.findByText('Continua tudo conectado.')).toBeInTheDocument();

    expect(screen.getAllByText(/2 conexões: Jira conectado/)).toHaveLength(1);
    expect(screen.getAllByText(/sem mudança desde a última leitura nesta conversa/)).toHaveLength(1);
  });
});
