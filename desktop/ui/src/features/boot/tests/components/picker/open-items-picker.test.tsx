import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import type { OpenWorkItem, ProjectIntegration, ProjectOpenItems } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import type { BootApi } from '../../../service/boot-api';
import { OpenItemsPicker } from '../../../components/picker/open-items-picker';

const daysAgo = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();

const item = (over: Partial<OpenWorkItem>): OpenWorkItem => ({
  source: 'jira',
  key: 'APP-1',
  title: 'Algo',
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: 'https://example.test/APP-1',
  updatedAt: daysAgo(2),
  assignees: ['ana'],
  ...over
});

const ITEMS: OpenWorkItem[] = [
  item({ key: 'APP-1', title: 'Corrigir arredondamento', type: 'Bug', priority: 'High', assignees: [] }),
  item({
    key: 'APP-2',
    title: 'Cobrar frete por região',
    type: 'Story',
    statusCategory: 'inProgress',
    status: 'Em andamento'
  }),
  item({ key: 'APP-3', title: 'Atualizar dependências', type: 'Task', updatedAt: daysAgo(60) }),
  item({ key: 'APP-4', title: 'Tela de login quebra', type: 'Bug', priority: 'Low' })
];

const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60_000).toISOString();

const jiraSource = (over: Partial<ProjectIntegration> & { syncedAt?: string | null } = {}): ProjectIntegration => {
  const { syncedAt = minutesAgo(1), ...rest } = over;
  return {
    id: 'i-1',
    projectId: 'p-1',
    connectionId: 'c-1',
    provider: 'jira',
    scope: { resource: 'ESM0036', resourceName: 'ESM0036', dataKinds: ['issues'] },
    policy: { feedsKnowledge: false, ide: 'none' },
    linkedAt: minutesAgo(100_000),
    connectionName: 'Jira',
    connectionStatus: 'connected',
    checkpoint: null,
    syncing: false,
    lastSync: null,
    items: { total: 1, byKind: {}, byStatusCategory: {}, lastSyncedAt: syncedAt },
    ...rest
  } as ProjectIntegration;
};

function renderPicker(items: OpenWorkItem[] = ITEMS, feed: Partial<ProjectOpenItems> = {}) {
  const api = {
    taskSources: {
      list: vi.fn().mockResolvedValue([jiraSource()]),
      sync: vi.fn().mockResolvedValue({})
    },
    openItems: vi.fn().mockResolvedValue({
      projectId: 'p-1',
      generatedAt: new Date().toISOString(),
      complete: true,
      total: items.length,
      items,
      limitations: [],
      ...feed
    })
  } as unknown as BootApi;
  const onPick = vi.fn();
  const onRemoved = vi.fn();
  const view = render(
    <AppProviders>
      <OpenItemsPicker api={api} projectId="p-1" onPick={onPick} onRemoved={onRemoved} />
    </AppProviders>
  );
  return { ...view, onPick, onRemoved };
}

const summary = () => screen.findByRole('list', { name: 'Resumo das tarefas abertas' });
const rowKeys = () =>
  screen
    .getAllByRole('button', { name: /^Ver a tarefa/ })
    .map((button) => /APP-\d/.exec(button.getAttribute('aria-label') ?? '')?.[0]);

const rowOf = (key: string, title: string) => screen.getByRole('button', { name: `Ver a tarefa ${key}: ${title}` });

describe('OpenItemsPicker · tipo e métricas das tarefas', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('resume por tipo e por sinal de atenção, só com o que a lista tem', async () => {
    renderPicker();
    const metrics = within(await summary());

    expect(metrics.getByRole('button', { name: /^Bugs: 2/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Funcionalidades: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Tarefas: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Prioridade alta: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Sem responsável: 1/ })).toBeInTheDocument();
    expect(metrics.getByRole('button', { name: /^Paradas: 1/ })).toBeInTheDocument();
    expect(metrics.queryByText('Épicos')).not.toBeInTheDocument();
  });

  it('sem tarefa parada ou sem responsável, esses números não aparecem', async () => {
    renderPicker([item({ key: 'APP-9', type: 'Bug' })]);
    const metrics = within(await summary());

    expect(metrics.getByRole('button', { name: /^Bugs: 1/ })).toBeInTheDocument();
    expect(metrics.queryByRole('button', { name: /^Paradas/ })).not.toBeInTheDocument();
    expect(metrics.queryByRole('button', { name: /^Sem responsável/ })).not.toBeInTheDocument();
  });

  it('dentro de cada situação, a prioridade mais alta vem primeiro e o bug antes do resto', async () => {
    renderPicker();
    await summary();

    // A fazer: APP-1 (Bug, alta), APP-4 (Bug, baixa), APP-3 (Task, sem prioridade); em andamento: APP-2.
    expect(rowKeys()).toEqual(['APP-2', 'APP-1', 'APP-4', 'APP-3']);
  });

  it('clicar em Bugs mostra só os bugs, e clicar de novo mostra tudo', async () => {
    renderPicker();
    const metrics = within(await summary());

    await userEvent.click(metrics.getByRole('button', { name: /^Bugs: 2/ }));
    expect(metrics.getByRole('button', { name: /^Bugs: 2/ })).toHaveAttribute('aria-pressed', 'true');
    expect(rowKeys()).toEqual(['APP-1', 'APP-4']);

    await userEvent.click(metrics.getByRole('button', { name: /^Bugs: 2/ }));
    expect(rowKeys()).toHaveLength(4);
  });

  it('os atalhos do resumo se combinam, e cada um aparece como filtro em vigor', async () => {
    renderPicker();
    const metrics = within(await summary());

    await userEvent.click(metrics.getByRole('button', { name: /^Paradas: 1/ }));
    expect(rowKeys()).toEqual(['APP-3']);

    await userEvent.click(metrics.getByRole('button', { name: /^Sem responsável: 1/ }));
    expect(screen.getByText('Nenhuma tarefa com esses filtros')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Remover filtro: Paradas há 30+ dias' }));
    expect(rowKeys()).toEqual(['APP-1']);
  });

  it('a linha mostra o tipo, a prioridade e a idade, e o leitor de tela as recebe como descrição', async () => {
    renderPicker();
    await summary();

    const row = rowOf('APP-1', 'Corrigir arredondamento');
    expect(row).toHaveTextContent('Bug');
    expect(row).toHaveTextContent('Prioridade High');
    expect(row).toHaveTextContent('atualizada há 2 dias');
    expect(row).toHaveAccessibleDescription(/Bug.*Prioridade High/);
  });

  it('a prévia traz tipo, prioridade e a data com a idade', async () => {
    renderPicker();
    await summary();

    await userEvent.click(rowOf('APP-3', 'Atualizar dependências'));

    const preview = within(screen.getByRole('complementary', { name: 'Prévia da tarefa' }));
    expect(preview.getByText('Sem prioridade')).toBeInTheDocument();
    expect(preview.getByText(/sem mudança há 30 dias ou mais/)).toBeInTheDocument();
  });

  it('selecionar só abre a prévia; o pedido abre pelo botão principal', async () => {
    const { onPick } = renderPicker();
    await summary();

    await userEvent.click(rowOf('APP-1', 'Corrigir arredondamento'));
    expect(onPick).not.toHaveBeenCalled();
    expect(rowOf('APP-1', 'Corrigir arredondamento')).toHaveAttribute('aria-current', 'true');

    await userEvent.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));
    expect(onPick).toHaveBeenCalledWith(expect.objectContaining({ key: 'APP-1' }));
  });

  it('Esc fecha a prévia e devolve o foco à linha', async () => {
    renderPicker();
    await summary();

    await userEvent.click(rowOf('APP-2', 'Cobrar frete por região'));
    // O foco está dentro da prévia quando a tecla chega.
    act(() => screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }).focus());
    await userEvent.keyboard('{Escape}');

    expect(screen.queryByRole('complementary', { name: 'Prévia da tarefa' })).not.toBeInTheDocument();
    expect(rowOf('APP-2', 'Cobrar frete por região')).toHaveFocus();
  });

  it('escolher a tarefa entrega o pedido e fecha a prévia, que não fica por cima do que abriu', async () => {
    const { onPick } = renderPicker();
    await summary();

    await userEvent.click(rowOf('APP-2', 'Cobrar frete por região'));
    await userEvent.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));

    expect(onPick).toHaveBeenCalledWith(expect.objectContaining({ key: 'APP-2' }));
    expect(screen.queryByRole('complementary', { name: 'Prévia da tarefa' })).not.toBeInTheDocument();
  });

  it('a busca acha pela chave e pelo título', async () => {
    renderPicker();
    await summary();

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar tarefas' }), 'app-4');
    expect(rowKeys()).toEqual(['APP-4']);

    await userEvent.clear(screen.getByRole('searchbox', { name: 'Buscar tarefas' }));
    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar tarefas' }), 'frete');
    expect(rowKeys()).toEqual(['APP-2']);
  });

  it('a busca sem resultado diz o que fazer, e limpar traz a lista de volta', async () => {
    renderPicker();
    await summary();

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar tarefas' }), 'inexistente');
    expect(screen.getByText('Nenhuma tarefa com esses filtros')).toBeInTheDocument();

    await userEvent.click(screen.getAllByRole('button', { name: 'Limpar filtros' })[0]!);
    expect(rowKeys()).toHaveLength(4);
  });

  it('o chip de situação filtra e mostra quantas tarefas cada uma tem', async () => {
    renderPicker();
    await summary();

    await userEvent.click(screen.getByRole('button', { name: 'Em andamento (1)' }));
    expect(rowKeys()).toEqual(['APP-2']);
    expect(screen.getByRole('button', { name: 'A fazer (3)' })).toBeInTheDocument();
  });

  it('os filtros avançados oferecem só o que a lista tem', async () => {
    renderPicker();
    await summary();
    await userEvent.click(screen.getByText('Mais filtros'));

    await userEvent.click(screen.getByRole('combobox', { name: 'Prioridade' }));
    const options = screen.getAllByRole('option').map((option) => option.textContent);
    expect(options).toEqual(['Todas', 'Alta', 'Baixa', 'Sem prioridade']);

    await userEvent.click(screen.getByRole('option', { name: 'Baixa' }));
    expect(rowKeys()).toEqual(['APP-4']);
    expect(screen.getByRole('button', { name: 'Remover filtro: Prioridade: Baixa' })).toBeInTheDocument();
  });

  it('o cabeçalho conta as tarefas e diz quando a lista é parcial ou está atrasada', async () => {
    renderPicker(ITEMS, { total: 40, complete: false });

    expect(await screen.findByText('4 tarefas abertas')).toBeInTheDocument();
    expect(screen.getByText('Mostrando as 4 mais recentes de 40')).toBeInTheDocument();
    expect(screen.getByText(/Sincronização incompleta/)).toBeInTheDocument();
  });

  it('sem tarefa aberta, explica por quê e o que esperar', async () => {
    renderPicker([]);

    expect(await screen.findByText('Nenhuma tarefa aberta')).toBeInTheDocument();
  });

  it('a consulta que falha orienta e deixa tentar de novo', async () => {
    const api = {
      taskSources: { list: vi.fn().mockResolvedValue([jiraSource()]), sync: vi.fn() },
      openItems: vi.fn().mockRejectedValue(new Error('falhou'))
    } as unknown as BootApi;
    render(
      <AppProviders>
        <OpenItemsPicker api={api} projectId="p-1" onPick={vi.fn()} onRemoved={vi.fn()} />
      </AppProviders>
    );

    expect(await screen.findByText(/não conseguiu ler as tarefas abertas/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }));
    expect(api.openItems).toHaveBeenCalledTimes(2);
  });

  it('tirar da lista a última tarefa de um filtro atualiza os números e deixa o filtro à vista para limpar', async () => {
    renderPicker();
    const metrics = within(await summary());

    await userEvent.click(metrics.getByRole('button', { name: /^Paradas: 1/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Remover da lista: APP-3: Atualizar dependências' }));

    expect(await screen.findByText('Nenhuma tarefa com esses filtros')).toBeInTheDocument();
    expect(within(await summary()).queryByRole('button', { name: /^Paradas/ })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Remover filtro: Paradas há 30+ dias' }));
    expect(rowKeys()).toHaveLength(3);
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPicker();
    await summary();
    await expectNoA11yViolations(container);
  });
});

/** Um Jira de mentira que muda de estado quando sincroniza, como o do usuário: no Jira a tarefa já está em andamento. */
function renderWithJira({
  syncedAt,
  sync,
  list
}: {
  syncedAt: string | null;
  sync?: () => Promise<unknown>;
  list?: () => Promise<ProjectIntegration[]>;
}) {
  const world = { synced: false, syncedAt };
  const stale = item({
    key: 'ESM0036-186',
    title: 'Isolar o atraso entre empresas',
    status: 'A fazer',
    statusCategory: 'todo'
  });
  const live = item({
    key: 'ESM0036-186',
    title: 'Isolar o atraso entre empresas',
    status: 'Fazendo',
    statusCategory: 'inProgress'
  });
  const api = {
    taskSources: {
      list: vi.fn(list ?? (async () => [jiraSource({ syncedAt: world.synced ? minutesAgo(0) : world.syncedAt })])),
      sync: vi.fn(
        sync ??
          (async () => {
            world.synced = true;
            return {};
          })
      )
    },
    openItems: vi.fn(async () => ({
      projectId: 'p-1',
      generatedAt: new Date().toISOString(),
      complete: true,
      total: 1,
      items: [world.synced ? live : stale],
      limitations: []
    }))
  };
  render(
    <AppProviders>
      <OpenItemsPicker api={api as unknown as BootApi} projectId="p-1" onPick={vi.fn()} onRemoved={vi.fn()} />
    </AppProviders>
  );
  return api;
}

// O status vem também no cabeçalho do grupo e no chip: o que importa aqui é o que o cartão da tarefa mostra.
const task186 = () => screen.getByRole('button', { name: /Ver a tarefa ESM0036-186/ });
const statusOf186 = () => within(task186()).getByText(/^(A fazer|Fazendo)$/).textContent;

describe('OpenItemsPicker · idade dos dados e atualização com o Jira', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('abre sincronizando quando a última leitura está velha, e a tarefa passa a mostrar o status do Jira', async () => {
    const api = renderWithJira({ syncedAt: minutesAgo(60 * 24 * 8) });

    await waitFor(() => expect(api.taskSources.sync).toHaveBeenCalledWith('p-1', 'i-1'));
    await waitFor(() => expect(statusOf186()).toBe('Fazendo'));
    expect(api.openItems).toHaveBeenCalledTimes(2);
  });

  it('abre sincronizando quando a fonte nunca sincronizou', async () => {
    const api = renderWithJira({ syncedAt: null });

    await waitFor(() => expect(api.taskSources.sync).toHaveBeenCalledTimes(1));
  });

  it('lista vazia enquanto a fonte é lida diz que está lendo, não que não há tarefa', async () => {
    let finish: () => void = () => undefined;
    let synced = false;
    const api = {
      taskSources: {
        list: vi.fn(async () => [jiraSource({ syncedAt: synced ? minutesAgo(0) : null })]),
        sync: vi.fn(
          () =>
            new Promise((resolve) => {
              finish = () => {
                synced = true;
                resolve({});
              };
            })
        )
      },
      openItems: vi.fn(async () => ({
        projectId: 'p-1',
        generatedAt: new Date().toISOString(),
        complete: synced,
        total: synced ? 1 : 0,
        items: synced ? [item({ key: 'ESM0036-186', title: 'Isolar o atraso' })] : [],
        limitations: []
      }))
    };
    render(
      <AppProviders>
        <OpenItemsPicker api={api as unknown as BootApi} projectId="p-1" onPick={vi.fn()} onRemoved={vi.fn()} />
      </AppProviders>
    );

    expect(await screen.findByText('Lendo as tarefas')).toBeInTheDocument();
    expect(screen.queryByText('Nenhuma tarefa aberta')).not.toBeInTheDocument();
    finish();
    expect(await screen.findByRole('button', { name: /Ver a tarefa ESM0036-186/ })).toBeInTheDocument();
    expect(screen.queryByText('Lendo as tarefas')).not.toBeInTheDocument();
  });

  it('lista vazia antes de saber se a fonte precisa ser lida não afirma que não há tarefa', async () => {
    let answer: (sources: ProjectIntegration[]) => void = () => undefined;
    const api = {
      taskSources: {
        list: vi.fn(() => new Promise<ProjectIntegration[]>((resolve) => (answer = resolve))),
        sync: vi.fn()
      },
      openItems: vi.fn(async () => ({
        projectId: 'p-1',
        generatedAt: new Date().toISOString(),
        complete: true,
        total: 0,
        items: [],
        limitations: []
      }))
    };
    render(
      <AppProviders>
        <OpenItemsPicker api={api as unknown as BootApi} projectId="p-1" onPick={vi.fn()} onRemoved={vi.fn()} />
      </AppProviders>
    );

    expect(await screen.findByText('Lendo as tarefas')).toBeInTheDocument();
    expect(screen.queryByText('Nenhuma tarefa aberta')).not.toBeInTheDocument();
    answer([jiraSource({ syncedAt: minutesAgo(1) })]);
    expect(await screen.findByText('Nenhuma tarefa aberta')).toBeInTheDocument();
    expect(api.taskSources.sync).not.toHaveBeenCalled();
  });

  it('leitura recente não chama o Jira de novo ao abrir', async () => {
    const api = renderWithJira({ syncedAt: minutesAgo(2) });

    expect(await screen.findByRole('button', { name: /Ver a tarefa ESM0036-186/ })).toBeInTheDocument();
    expect(api.taskSources.sync).not.toHaveBeenCalled();
    expect(statusOf186()).toBe('A fazer');
  });

  it('o selo mostra quando o Jira foi lido, não a hora em que a lista foi montada', async () => {
    renderWithJira({ syncedAt: minutesAgo(5) });

    const label = await screen.findByText(/^Sincronizado /);
    expect(label).toHaveTextContent(/às \d{2}:\d{2}/);
    expect(screen.queryByText(/^Atualizado/)).not.toBeInTheDocument();
  });

  it('o botão Atualizar sincroniza na hora, mesmo com a leitura recente', async () => {
    const api = renderWithJira({ syncedAt: minutesAgo(2) });
    await screen.findByRole('button', { name: /Ver a tarefa ESM0036-186/ });

    await userEvent.click(screen.getByRole('button', { name: 'Atualizar' }));

    await waitFor(() => expect(api.taskSources.sync).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(statusOf186()).toBe('Fazendo'));
  });

  it('enquanto sincroniza, diz com quem e bloqueia um segundo pedido', async () => {
    let finish: () => void = () => undefined;
    renderWithJira({
      syncedAt: minutesAgo(60 * 24),
      sync: () => new Promise((resolve) => (finish = () => resolve({})))
    });

    expect(await screen.findByText('Atualizando com Jira…')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Atualizar' })).toBeDisabled();
    finish();
  });

  it('se o Jira não sincroniza, a lista continua e o selo diz que não atualizou, com a data da leitura que vale', async () => {
    const api = renderWithJira({
      syncedAt: minutesAgo(60 * 24 * 8),
      sync: () => Promise.reject(new Error('sem acesso')),
      list: async () => [jiraSource({ syncedAt: minutesAgo(60 * 24 * 8) })]
    });

    expect(
      await screen.findByText(/Não foi possível atualizar com Jira; a lista mostra a leitura de/)
    ).toBeInTheDocument();
    expect(statusOf186()).toBe('A fazer');
    expect(api.taskSources.sync).toHaveBeenCalledTimes(1);
  });

  it('uma sincronização que terminou como falha também avisa', async () => {
    const failed = jiraSource({
      syncedAt: minutesAgo(60 * 24 * 8),
      lastSync: {
        id: 's-1',
        startedAt: minutesAgo(0),
        finishedAt: minutesAgo(0),
        status: 'failed',
        incremental: true,
        pages: 0,
        fetched: 0,
        created: 0,
        updated: 0,
        unchanged: 0,
        error: { code: 'INTEGRATION_AUTH_FAILED', message: 'x', at: minutesAgo(0) }
      }
    });
    renderWithJira({ syncedAt: minutesAgo(60 * 24 * 8), list: async () => [failed] });

    expect(await screen.findByText(/Não foi possível atualizar com Jira/)).toBeInTheDocument();
  });

  it('sem conseguir ler as fontes, a lista aparece como antes e sem selo de "atualizado"', async () => {
    renderWithJira({ syncedAt: null, list: () => Promise.reject(new Error('motor fora')) });

    expect(await screen.findByRole('button', { name: /Ver a tarefa ESM0036-186/ })).toBeInTheDocument();
    expect(screen.queryByText(/Sincronizado|Atualizado/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Atualizar' })).not.toBeInTheDocument();
  });
});
