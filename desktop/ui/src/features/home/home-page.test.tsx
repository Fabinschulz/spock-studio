import bootAnswered from '@contracts/fixtures/boot/start-answered.json';
import bootCapabilities from '@contracts/fixtures/boot/capabilities.json';
import bootClarify from '@contracts/fixtures/boot/start-clarify.json';
import bootHandoff from '@contracts/fixtures/boot/start-handoff.json';
import bootList from '@contracts/fixtures/boot/list.json';
import bootProject from '@contracts/fixtures/boot/project.json';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { ConversationProvider, createConversationStore, type ConversationStore } from '@/features/conversation-state';
import { ProjectPickError, ProjectSelectionProvider, type ProjectPickerPort } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { readHandoff, readReturnTarget } from '@/shared/routing';
import { bootListSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { HomePage } from './home-page';

const invoke = vi.fn();
vi.mock('@tauri-apps/api/core', () => ({ invoke: (...args: unknown[]) => invoke(...args) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn().mockResolvedValue(() => undefined) }));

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
  applied?: boolean;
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
}

function engine(facts: Facts): EngineClient {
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
      if (method === 'engineering.harness') return { applied: facts.applied ?? false } as never;
      if (method === 'run.list')
        return schema.parse({
          runs: params.states ? [] : (facts.runs ?? []),
          nextCursor: null,
          summary: { total: 0, running: 0, awaitingApproval: 0, completed: 0, failed: 0 }
        });
      if (method === 'management.workitems' && facts.openItems) return schema.parse(facts.openItems);
      if (method === 'boot.list') return schema.parse(facts.bootList ? facts.bootList() : { boots: [] });
      if (method.startsWith('boot.') && facts.boot) return schema.parse(facts.boot(method, params));
      if (method === 'conversation.turn' && facts.conversation) return schema.parse(facts.conversation(params));
      if (method === 'workspace.session.read')
        return schema.parse({
          session: {
            contract: 'workspace.session.v1',
            projectId: String(params.projectId ?? 'p-1'),
            version: 0,
            updatedAt: '2026-12-13T12:00:00Z',
            messages: facts.sessionMessages ? facts.sessionMessages() : [],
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
      <p data-testid="return">{readReturnTarget(state)?.label ?? ''}</p>
    </>
  );
}

interface Options {
  /** A conversa guardada acima das rotas; passar a mesma a uma segunda montagem é voltar à Home depois de sair dela. */
  conversations?: ConversationStore;
  /** O projeto da última vez já aberto ao montar: a Home de quem volta de outra tela, com o projeto ainda escolhido. */
  restoreLast?: boolean;
  picker?: Partial<ProjectPickerPort>;
  client?: EngineClient;
  findShortcuts?: Parameters<typeof HomePage>[0]['findShortcuts'];
}

function renderHome({ picker = {}, client = engine({}), findShortcuts, conversations, restoreLast }: Options = {}) {
  const port: ProjectPickerPort = { pick: vi.fn().mockResolvedValue(null), ...picker };
  const view = render(
    <AppProviders>
      <ProjectSelectionProvider picker={port} restoreLast={restoreLast}>
        <ConversationProvider store={conversations}>
          <MemoryRouter>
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

describe('Início · quem ainda não tem projeto', () => {
  it('pergunta o que a pessoa quer fazer e oferece o caminho para começar', () => {
    renderHome();

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que vamos construir hoje?');
    expect(screen.getByRole('button', { name: 'Abrir projeto' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Abrir um projeto' })).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Sugestões para começar' })).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Explorar o Spock' })).not.toBeInTheDocument();
  });

  it('conectar o primeiro projeto pede a pasta e só segue com ela', async () => {
    const { port } = renderHome();

    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));

    expect(port.pick).toHaveBeenCalled();
    expect(screen.getByTestId('where')).toHaveTextContent(/^\/$/);
  });

  it('o próximo passo basta; a lista completa só abre se a pessoa pedir', async () => {
    renderHome();

    expect(screen.getByRole('region', { name: 'Abrir um projeto' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Primeiros passos' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Ver todos os primeiros passos' }));

    const steps = screen.getByRole('region', { name: 'Primeiros passos' });
    expect(within(steps).getByText('0 de 4 concluídos')).toBeInTheDocument();
    expect(within(steps).getAllByRole('listitem')).toHaveLength(4);
    expect(within(steps).getByRole('button', { name: 'Selecionar pasta' })).toBeInTheDocument();
    expect(within(steps).getByText('Depois de abrir um projeto')).toBeInTheDocument();
    expect(within(steps).getByRole('link', { name: 'Ver as opções' })).toHaveAttribute('href', '/conexoes/modelos');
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

function activityKindsDetails() {
  const summary = screen.getByText(/Avançado: marcar um tipo|Escolher o tipo de atividade|Tipo marcado:/);
  return summary.closest('details')!;
}

function expectActivityKindsClosed() {
  expect(activityKindsDetails()).not.toHaveAttribute('open');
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
    await screen.findByRole('button', { name: 'Projeto conectado' });

    const visible = document.body.textContent ?? '';
    for (const term of ['Boot', 'MCP', 'RAG', 'harness', 'Harness', 'capacidade', 'pipeline', 'juiz', 'juízes']) {
      expect(visible, `"${term}" apareceu na Home`).not.toContain(term);
    }
  });

  it('a faixa de situação, aberta, também fica sem o vocabulário interno', async () => {
    await openReadyProject();
    await userEvent.click(await screen.findByRole('button', { name: 'Projeto conectado' }));
    const strip = await screen.findByRole('list', { name: 'Situação do projeto' });

    for (const term of ['Boot', 'MCP', 'RAG', 'harness', 'Harness', 'capacidade', 'pipeline', 'Provedor']) {
      expect(strip.textContent ?? '', `"${term}" apareceu na faixa de situação`).not.toContain(term);
    }
    expect(within(strip).getByText('Ambiente')).toBeInTheDocument();
  });

  it('o estado do projeto é uma pílula, e a faixa de situação só abre sob pedido', async () => {
    await openReadyProject();

    expect(screen.queryByRole('list', { name: 'Situação do projeto' })).not.toBeInTheDocument();
    await userEvent.click(await screen.findByRole('button', { name: 'Projeto conectado' }));

    expect(await screen.findByRole('list', { name: 'Situação do projeto' })).toBeInTheDocument();
  });

  it('o histórico e as atividades ficam num painel, sem tirar a conversa da tela', async () => {
    await openReadyProject();

    expect(screen.queryByRole('region', { name: 'Pedidos recentes' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Histórico e atividades' }));

    expect(await screen.findByRole('button', { name: 'Fechar o histórico' })).toBeInTheDocument();
    expect(screen.getByTestId('where')).toHaveTextContent('/configurar');
  });

  it('o cartão Atividades dos recursos abre o mesmo painel', async () => {
    await openReadyProject();

    await userEvent.click(
      within(screen.getByRole('region', { name: 'Recursos do projeto' })).getByRole('button', { name: /Atividades/ })
    );

    expect(await screen.findByRole('button', { name: 'Fechar o histórico' })).toBeInTheDocument();
  });
});

describe('Início · próximo passo', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };

  it('sem projeto, o próximo passo é abrir um, com um botão só', async () => {
    const { port } = renderHome();

    const card = screen.getByRole('region', { name: 'Abrir um projeto' });
    expect(card).toHaveTextContent('Seu próximo passo · 1 de 4');

    await userEvent.click(within(card).getByRole('button', { name: 'Selecionar pasta' }));
    expect(port.pick).toHaveBeenCalled();
  });

  it('com o projeto pronto, o próximo passo é o primeiro que o motor não confirmou, e diz quando é opcional', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ model: true, applied: true, connections: 0 }) });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));

    const card = await screen.findByRole('region', { name: 'Conectar ferramentas' });

    expect(card).toHaveTextContent('Seu próximo passo · 4 de 4 · opcional');
    expect(within(card).getByRole('link', { name: 'Conectar' })).toHaveAttribute('href', '/integracoes');
  });

  async function openReadyProject(facts: Facts) {
    hosted();
    renderHome({ picker: withProject, client: engine({ applied: true, ...facts }) });
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }

  it('sem chave nem agente, o passo da IA mostra as duas maneiras lado a lado, com um botão para cada', async () => {
    await openReadyProject({ model: false, agent: false });

    const card = await screen.findByRole('region', { name: 'Duas maneiras de usar IA no Spock' });

    expect(within(card).getByText('Sem chave')).toBeInTheDocument();
    expect(within(card).getByText('Nenhum agente encontrado')).toBeInTheDocument();
    expect(within(card).getByRole('link', { name: 'Configurar a chave' })).toHaveAttribute('href', '/conexoes/modelos');
    expect(within(card).getByRole('link', { name: 'Ver como instalar e ligar' })).toHaveAttribute(
      'href',
      '/agentes/ide'
    );
    expect(within(card).getByRole('button', { name: 'Ocultar' })).toBeInTheDocument();
  });

  it('um agente instalado já vale como maneira de usar IA: o passo é dado como feito e o cartão não aparece', async () => {
    await openReadyProject({ model: false, agent: true, connections: 0 });

    expect(await screen.findByRole('region', { name: 'Conectar ferramentas' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Duas maneiras de usar IA no Spock' })).not.toBeInTheDocument();
  });

  it('com os primeiros passos ocultos, o cartão também some', async () => {
    renderHome();

    await userEvent.click(screen.getByRole('button', { name: 'Ocultar' }));

    expect(screen.queryByText(/Seu próximo passo/)).not.toBeInTheDocument();
  });
});

describe('Início · com projeto aberto', () => {
  const withProject = { pick: vi.fn().mockResolvedValue(project), recents: vi.fn().mockResolvedValue([recent]) };

  async function openProject() {
    await userEvent.click(screen.getByRole('button', { name: 'Abrir projeto' }));
    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/configurar'));
  }

  it('com projeto, a Home mostra só o campo, as sugestões e os recursos do projeto', async () => {
    renderHome({ picker: withProject });
    await openProject();

    const chips = screen.getByRole('list', { name: 'Sugestões para começar' });
    expect(
      within(chips)
        .getAllByRole('button')
        .map((button) => button.textContent)
    ).toEqual(['Investigar um bug', 'Listar tarefas', 'Preparar implementação', 'Analisar projeto']);

    const resources = screen.getByRole('region', { name: 'Recursos do projeto' });
    expect(within(resources).getByRole('button', { name: /Tarefas/ })).toBeInTheDocument();
    expect(within(resources).getByRole('link', { name: /Conexões/ })).toHaveAttribute('href', '/integracoes');
    expect(within(resources).getByRole('button', { name: /Atividades/ })).toBeInTheDocument();
    expect(within(resources).getByRole('link', { name: /Conhecimento/ })).toHaveAttribute(
      'href',
      '/projeto/conhecimento'
    );
  });

  it('as sugestões saem quando a conversa começa, e os recursos continuam disponíveis', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootAnswered }) });
    await openProject();

    await userEvent.type(
      screen.getByRole('textbox', { name: 'O que você deseja fazer?' }),
      'Quais tecnologias?{Enter}'
    );
    await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });

    expect(screen.queryByRole('list', { name: 'Sugestões para começar' })).not.toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Recursos do projeto' })).toBeInTheDocument();
  });

  it('os primeiros passos marcam só o que o motor confirma', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ model: true, applied: true, connections: 0 }) });
    await openProject();

    await userEvent.click(await screen.findByRole('button', { name: 'Ver todos os primeiros passos' }));
    const steps = screen.getByRole('region', { name: 'Primeiros passos' });
    expect(await within(steps).findByText('3 de 4 concluídos')).toBeInTheDocument();
    expect(within(steps).getAllByRole('img', { name: 'Concluído' })).toHaveLength(3);
    expect(within(steps).getByRole('link', { name: 'Conectar' })).toHaveAttribute('href', '/integracoes');
  });

  it('com tudo feito, os primeiros passos saem da tela', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ model: true, applied: true, connections: 2 }) });
    await openProject();

    await waitFor(() => expect(screen.queryByRole('region', { name: 'Primeiros passos' })).not.toBeInTheDocument());
  });

  it('ocultar os primeiros passos vale para a próxima abertura, e dá para trazê-los de volta', async () => {
    renderHome();

    await userEvent.click(screen.getByRole('button', { name: 'Ocultar' }));
    expect(screen.queryByRole('region', { name: 'Primeiros passos' })).not.toBeInTheDocument();
    expect(window.localStorage.getItem('spock.setup')).toBe('hidden');

    await userEvent.click(screen.getByRole('button', { name: 'Mostrar os primeiros passos' }));
    expect(screen.getByRole('region', { name: 'Primeiros passos' })).toBeInTheDocument();
  });

  it('quem pediu o guia o vê mesmo com tudo feito, e pode ocultá-lo de novo', async () => {
    window.localStorage.setItem('spock.setup', 'shown');
    hosted();
    renderHome({ picker: withProject, client: engine({ model: true, applied: true, connections: 2 }) });
    await openProject();

    expect(await screen.findByRole('region', { name: 'Primeiros passos' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Ocultar' }));
    expect(screen.queryByRole('region', { name: 'Primeiros passos' })).not.toBeInTheDocument();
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

  async function openActivityKinds() {
    const details = activityKindsDetails();
    if (!details.hasAttribute('open'))
      await userEvent.click(screen.getByText(/Avançado: marcar um tipo|Escolher o tipo de atividade|Tipo marcado:/));
  }

  it('o tipo fica fechado; ao abrir, a pessoa marca e a escolha passa a valer', async () => {
    renderHome();
    expectActivityKindsClosed();

    await openActivityKinds();
    await userEvent.click(screen.getByRole('radio', { name: 'Nova ideia' }));
    expect(screen.getByRole('radio', { name: 'Nova ideia' })).toBeChecked();
    expect(screen.getByText(/Tipo marcado: Nova ideia/)).toBeInTheDocument();
  });

  it('oferece os quatro caminhos sob o avançado, com nomes que dizem para que servem', async () => {
    renderHome();
    await openActivityKinds();

    expect(screen.getAllByRole('radio').map((radio) => radio.getAttribute('value'))).toEqual([
      'request',
      'agent',
      'assistant',
      'idea'
    ]);
    expect(screen.getByRole('radio', { name: 'Pergunta sobre o código' })).toBeInTheDocument();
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

    await openActivityKinds();
    await userEvent.click(screen.getByRole('radio', { name: 'Pergunta sobre o andamento' }));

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

    await openActivityKinds();
    await userEvent.click(screen.getByRole('radio', { name: 'Pergunta sobre o código' }));

    expect(await screen.findByRole('note')).toHaveTextContent(/nenhuma foi encontrada/);
  });

  it('não avisa nada enquanto o tipo não foi marcado; avisa ao marcar um que depende do que falta', async () => {
    hosted();
    const { client } = renderHome({ client: engine({ model: false, agent: false }) });
    await userEvent.type(field(), 'trocar a cor do botão');
    await waitFor(() => expect(client.request).toHaveBeenCalledWith('aitool.list', {}, expect.anything()));
    await waitFor(() => expect(client.request).toHaveBeenCalledWith('model.status', {}, expect.anything()));

    expect(screen.queryByRole('note')).not.toBeInTheDocument();

    await openActivityKinds();
    await userEvent.click(screen.getByRole('radio', { name: 'Pergunta sobre o andamento' }));
    expect(await screen.findByRole('note')).toBeInTheDocument();
  });

  it('fora do aplicativo não há motor para perguntar, então não há aviso', async () => {
    renderHome();

    await userEvent.type(field(), 'Quais são os riscos do projeto?');

    expect(screen.queryByRole('note')).not.toBeInTheDocument();
  });

  it('só continua com texto, e explica o que vai acontecer', async () => {
    renderHome();

    expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled();
    expect(screen.queryByText('Ao continuar')).not.toBeInTheDocument();
    expect(field()).toHaveAccessibleDescription(/Analisa o pedido no projeto e mostra o impacto/);
    expect(field()).toHaveAccessibleDescription(/Ao continuar, você escolhe a pasta do projeto/);

    await userEvent.type(field(), 'trocar o contrato de autenticação');

    const preview = screen.getByRole('status', { name: 'Prévia ao continuar' });
    expect(preview).toHaveTextContent(/Abre Pedido de engenharia:/);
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
    await userEvent.click(screen.getByRole('button', { name: 'Continuar' }));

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

  it('antes de enviar, a prévia diz que o preparo fica na Home', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({}) });

    await userEvent.type(field(), 'Quais tecnologias o projeto usa?');

    expect(screen.getByRole('status', { name: 'Prévia ao continuar' })).toHaveTextContent(
      /interpreta o pedido.*plano.*próximo passo/i
    );
  });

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

  it('abrir a tela sugerida leva o texto junto, como antes', async () => {
    hosted();
    renderHome({ picker: withProject, client: engine({ boot: () => bootHandoff }) });

    await userEvent.type(field(), 'Configurar meu ambiente{Enter}');
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await userEvent.click(within(card).getByRole('button', { name: /Configurar|Abrir/ }));

    expect(screen.getByTestId('where')).toHaveTextContent('/configurar');
    expect(screen.getByTestId('handoff')).toHaveTextContent('Configurar meu ambiente');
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

    expect(screen.getByTestId('where')).toHaveTextContent('/pedido');
    expect(screen.getByTestId('handoff')).toHaveTextContent('Atuar na tarefa APP-2: Cobrar frete por região');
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

    const kinds = screen.getByText(/Avançado: marcar um tipo|Escolher o tipo de atividade|Tipo marcado:/);
    await userEvent.click(kinds);
    await userEvent.click(screen.getByRole('radio', { name: 'Nova ideia' }));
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

  it('com um pedido em preparo o Continuar espera: um segundo Enter não cria outro Boot', async () => {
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
    await waitFor(() => expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled());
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
    if (screen.queryByRole('button', { name: 'Fechar o histórico' })) return;
    await userEvent.click(await screen.findByRole('button', { name: 'Histórico e atividades' }));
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

  it('Retomar grava o turno e mostra Retomada na timeline', async () => {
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
    await waitFor(() => {
      const append = vi
        .mocked(client.request)
        .mock.calls.find(
          ([method, params]) =>
            method === 'workspace.session.append' && Array.isArray((params as { messages?: unknown }).messages)
        );
      expect(append?.[1]).toMatchObject({
        projectId: 'p-1',
        messages: [
          { role: 'user', text: resumed.boot.request },
          { role: 'assistant', bootId: resumed.boot.id }
        ]
      });
    });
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
