import analyzeFixture from '@contracts/fixtures/golden/planning-analyze.json';
import approveFixture from '@contracts/fixtures/golden/planning-approve.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError } from '@/shared/api';
import { createValueStore, type ValueStore } from '@/shared/utils';
import { AppProviders } from '@/shared/components';
import type { OpenWorkItem, ProjectIntegration, ProjectOpenItems } from '@/shared/schema';
import { planningOutcomeResultSchema, planningPlanResultSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import { MemoryRouter } from 'react-router';

import { CLOSED_TASK_VIEW, type TaskViewMemory } from '../../../hooks/use-task-view';
import type { BootApi } from '../../../service/boot-api';
import { OpenItemsPicker } from '../../../components/picker/open-items-picker';

const daysAgo = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();

const item = (over: Partial<OpenWorkItem>): OpenWorkItem => ({
  source: 'jira',
  key: 'ABC-1',
  title: 'Algo',
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: 'https://example.test/ABC-1',
  updatedAt: daysAgo(2),
  assignees: ['Ana Souza'],
  ...over
});

const ITEMS: OpenWorkItem[] = [
  item({ key: 'ABC-1', title: 'Corrigir arredondamento', type: 'Bug', description: 'Mexe em src/Billing/Invoice.cs.' }),
  item({
    key: 'ABC-2',
    title: 'Cobrar frete por região',
    type: 'Story',
    statusCategory: 'inProgress',
    status: 'Em andamento',
    assignees: ['Bia Lima']
  }),
  item({ key: 'ABC-3', title: 'Atualizar dependências', assignees: [] }),
  item({ key: 'ABC-4', title: 'Tela de login quebra', type: 'Bug', assignees: ['Ana Souza'] })
];

const jiraSource = (): ProjectIntegration =>
  ({
    id: 'i-1',
    projectId: 'p-1',
    connectionId: 'c-1',
    provider: 'jira',
    scope: { resource: 'ABC', resourceName: 'ABC', dataKinds: ['issues'] },
    policy: { feedsKnowledge: false, ide: 'none' },
    linkedAt: daysAgo(100),
    connectionName: 'Jira',
    connectionStatus: 'connected',
    checkpoint: null,
    syncing: false,
    lastSync: null,
    items: { total: 1, byKind: {}, byStatusCategory: {}, lastSyncedAt: new Date().toISOString() }
  }) as ProjectIntegration;

const analyzed = planningOutcomeResultSchema.parse(analyzeFixture);
const approved = planningPlanResultSchema.parse(approveFixture);

type Outcome = typeof analyzed;

/** O plano do motor (fixture golden) recortado para as chaves pedidas: o que a tela mostra tem de bater com a seleção que a gerou. */
const planFor = (keys: string[], over: { version?: number; parentVersion?: number | null } = {}): Outcome => {
  const outcome = structuredClone(analyzed);
  outcome.plan.content.selection = keys;
  outcome.plan.content.items = analyzed.plan.content.items.filter((entry) => keys.includes(entry.key));
  outcome.plan.version = over.version ?? 1;
  outcome.plan.parentVersion = over.parentVersion ?? null;
  return outcome;
};

const feedOf = (items: OpenWorkItem[], over: Partial<ProjectOpenItems> = {}): ProjectOpenItems => ({
  projectId: 'p-1',
  generatedAt: new Date().toISOString(),
  complete: true,
  total: items.length,
  items,
  limitations: [],
  ...over
});

/** A memória da conversa por projeto: quem a passa de uma montagem para a outra simula sair da Home e voltar. */
interface Memory {
  selection: ValueStore<ReadonlySet<string>>;
  view: ValueStore<TaskViewMemory>;
}

const newMemory = (): Memory => ({
  selection: createValueStore<ReadonlySet<string>>(new Set()),
  view: createValueStore<TaskViewMemory>(CLOSED_TASK_VIEW)
});

interface Setup {
  items?: OpenWorkItem[];
  feed?: Partial<ProjectOpenItems>;
  api?: Record<string, unknown>;
  memory?: Memory;
  initialMine?: boolean;
}

function renderPicker({ items = ITEMS, feed = {}, api: extra = {}, memory, initialMine }: Setup = {}) {
  const openItems = vi.fn().mockResolvedValue(feedOf(items, feed));
  let planned: string[] = [];
  const planning = {
    analyze: vi.fn((_project: string, sent: { key: string }[]) => {
      planned = sent.map((entry) => entry.key);
      return Promise.resolve(planFor(planned));
    }),
    adjust: vi.fn(
      (_project: string, _plan: string, base: number, change: { add?: { key: string }[]; remove?: string[] }) => {
        planned = [
          ...planned.filter((key) => !change.remove?.includes(key)),
          ...(change.add ?? []).map((entry) => entry.key)
        ];
        return Promise.resolve(planFor(planned.sort(), { version: base + 1, parentVersion: base }));
      }
    ),
    approve: vi.fn().mockResolvedValue(approved),
    versions: vi.fn()
  };
  const api = {
    taskSources: { list: vi.fn().mockResolvedValue([jiraSource()]), sync: vi.fn().mockResolvedValue({}) },
    openItems,
    planning,
    signals: { workspaces: vi.fn().mockResolvedValue([]), runs: vi.fn().mockResolvedValue([]) },
    ...extra
  } as unknown as BootApi;
  const onPick = vi.fn();
  const onFollowCycle = vi.fn();
  const view = render(
    <AppProviders>
      <MemoryRouter>
        <OpenItemsPicker
          api={api}
          projectId="p-1"
          onPick={onPick}
          onFollowCycle={onFollowCycle}
          onRemoved={vi.fn()}
          selectionMemory={memory?.selection}
          viewMemory={memory?.view}
          initialMine={initialMine}
        />
      </MemoryRouter>
    </AppProviders>
  );
  return { ...view, onPick, onFollowCycle, openItems, planning, api };
}

type User = ReturnType<typeof userEvent.setup>;

const checkbox = (key: string, title: string) =>
  screen.findByRole('checkbox', { name: `Marcar a tarefa ${key}: ${title} para o plano` });
const allBox = () => screen.getByRole('checkbox', { name: /as tarefas da lista/ });

const ABC = (n: number) => ITEMS[n - 1] as OpenWorkItem;
const check = async (user: User, ...numbers: number[]) => {
  for (const n of numbers) await user.click(await checkbox(ABC(n).key, ABC(n).title));
};

const workspace = (branch: string) => ({
  workspaceId: `w-${branch}`,
  projectId: 'p-1',
  branch,
  baseBranch: null,
  baseCommit: null,
  kind: 'local',
  repositoryUrl: null,
  preparedAt: null,
  state: 'ready',
  assessment: { safe: true, reasons: [] },
  lastActivityAt: null
});

describe('OpenItemsPicker · seleção de várias tarefas', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('marca uma, várias, todas, desmarca uma e limpa tudo, com a contagem anunciada', async () => {
    const user = userEvent.setup();
    renderPicker();

    expect(await screen.findByText('Nenhuma tarefa marcada')).toBeInTheDocument();

    await check(user, 1);
    expect(screen.getByText('1 tarefa marcada')).toBeInTheDocument();
    expect(await checkbox('ABC-1', 'Corrigir arredondamento')).toBeChecked();

    await check(user, 2);
    expect(screen.getByText('2 tarefas marcadas')).toBeInTheDocument();

    await user.click(allBox());
    expect(screen.getByText('4 tarefas marcadas')).toBeInTheDocument();
    expect(allBox()).toBeChecked();

    await check(user, 3);
    expect(screen.getByText('3 tarefas marcadas')).toBeInTheDocument();
    expect(await checkbox('ABC-3', 'Atualizar dependências')).not.toBeChecked();
    expect((allBox() as HTMLInputElement).indeterminate).toBe(true);

    await user.click(screen.getByRole('button', { name: 'Limpar seleção' }));
    expect(screen.getByText('Nenhuma tarefa marcada')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Limpar seleção' })).not.toBeInTheDocument();
  });

  it('a contagem é um aviso falado (role status) que o leitor de tela anuncia a cada marca', async () => {
    const user = userEvent.setup();
    renderPicker();
    await check(user, 1, 2);

    const live = screen.getByText('2 tarefas marcadas');
    expect(live).toHaveAttribute('role', 'status');
    expect(live).toHaveAttribute('aria-live', 'polite');
  });

  it('marca e desmarca pelo teclado (Espaço) e o grupo da seleção tem nome', async () => {
    const user = userEvent.setup();
    renderPicker();
    const box = await checkbox('ABC-2', 'Cobrar frete por região');

    box.focus();
    await user.keyboard(' ');
    expect(box).toBeChecked();
    await user.keyboard(' ');
    expect(box).not.toBeChecked();
    expect(screen.getByRole('group', { name: 'Seleção de tarefas' })).toBeInTheDocument();
  });

  it('"marcar todas" respeita o filtro ativo e a seleção sobrevive a filtrar e a limpar o filtro', async () => {
    const user = userEvent.setup();
    renderPicker();
    await check(user, 3);

    await user.click(screen.getByRole('button', { name: /^Em andamento/ }));
    await user.click(allBox());
    expect(screen.getByText('2 tarefas marcadas (1 fora do filtro atual)')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /^Todas/ }));
    expect(await checkbox('ABC-3', 'Atualizar dependências')).toBeChecked();
    expect(await checkbox('ABC-2', 'Cobrar frete por região')).toBeChecked();
    expect(await checkbox('ABC-1', 'Corrigir arredondamento')).not.toBeChecked();
  });

  it('avisa quantas marcadas estão fora do filtro atual', async () => {
    const user = userEvent.setup();
    renderPicker();
    await check(user, 1, 2);

    await user.click(screen.getByRole('button', { name: /^Em andamento/ }));

    expect(screen.getByText('2 tarefas marcadas (1 fora do filtro atual)')).toBeInTheDocument();
  });

  it('abrir o detalhe de uma tarefa não marca nem desmarca nada', async () => {
    const user = userEvent.setup();
    renderPicker();
    await check(user, 1, 2);

    await user.click(await screen.findByRole('button', { name: 'Ver a tarefa ABC-3: Atualizar dependências' }));
    expect(screen.getAllByText('Atualizar dependências').length).toBeGreaterThan(1);
    expect(screen.getByText('2 tarefas marcadas')).toBeInTheDocument();
    expect(await checkbox('ABC-3', 'Atualizar dependências')).not.toBeChecked();

    await user.click(screen.getByRole('button', { name: 'Ver a tarefa ABC-1: Corrigir arredondamento' }));
    expect(screen.getByText('2 tarefas marcadas')).toBeInTheDocument();
    expect(await checkbox('ABC-1', 'Corrigir arredondamento')).toBeChecked();
  });

  it('uma só tarefa marcada segue o fluxo de sempre: abre o pedido, sem plano', async () => {
    const user = userEvent.setup();
    const { onPick, planning } = renderPicker();
    await check(user, 2);

    expect(screen.queryByRole('button', { name: /Planejar/ })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));

    expect(onPick).toHaveBeenCalledWith(ABC(2));
    expect(planning.analyze).not.toHaveBeenCalled();
  });

  it('o "Abrir pedido com esta tarefa" da prévia continua valendo', async () => {
    const user = userEvent.setup();
    const { onPick } = renderPicker();

    await user.click(await screen.findByRole('button', { name: 'Ver a tarefa ABC-4: Tela de login quebra' }));
    await user.click(screen.getByRole('button', { name: 'Abrir pedido com esta tarefa' }));

    expect(onPick).toHaveBeenCalledWith(ABC(4));
  });

  it('uma tarefa que sai da lista deixa de contar na seleção', async () => {
    const user = userEvent.setup();
    renderPicker();
    await check(user, 1, 2);

    await user.click(screen.getByRole('button', { name: 'Remover da lista: ABC-1: Corrigir arredondamento' }));

    expect(screen.getByText('1 tarefa marcada')).toBeInTheDocument();
  });

  it('não tem violação de acessibilidade com a seleção e o plano na tela', async () => {
    const user = userEvent.setup();
    const { container } = renderPicker();
    await check(user, 1, 2);
    await user.click(screen.getByRole('button', { name: 'Planejar as 2 selecionadas' }));
    await screen.findByRole('region', { name: 'Plano das tarefas selecionadas' });

    await expectNoA11yViolations(container);
  });
});

describe('OpenItemsPicker · só minhas, truncamento e selos', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it('"só minhas" aparece quando a fonte diz quem é a pessoa e filtra pelo responsável', async () => {
    const user = userEvent.setup();
    renderPicker({ feed: { viewers: ['Ana Souza'] } });

    await user.click(await screen.findByRole('button', { name: 'Só minhas (2)' }));

    expect(screen.getByRole('button', { name: /Ver a tarefa ABC-1/ })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Ver a tarefa ABC-4/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Ver a tarefa ABC-2/ })).not.toBeInTheDocument();
    expect(screen.getByText('2 de 4 tarefas')).toBeInTheDocument();
  });

  it('pedido "minhas" abre o quadro já filtrado, e Limpar volta à lista inteira', async () => {
    const user = userEvent.setup();
    renderPicker({ feed: { viewers: ['Ana Souza'] }, initialMine: true });

    expect(await screen.findByRole('button', { name: 'Só minhas (2)' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByText('2 de 4 tarefas')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Ver a tarefa ABC-2/ })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Só minhas (2)' }));
    expect(screen.getByRole('button', { name: /Ver a tarefa ABC-2/ })).toBeInTheDocument();
  });

  it('pedido "minhas" sem saber quem é a pessoa mostra a lista inteira, sem fingir o filtro', async () => {
    renderPicker({ feed: { viewers: [] }, initialMine: true });

    expect(await screen.findByRole('button', { name: /Ver a tarefa ABC-2/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Só minhas/ })).not.toBeInTheDocument();
  });

  it('sem saber quem é a pessoa (login Atlassian), o filtro não se oferece em vez de adivinhar', async () => {
    renderPicker({ feed: { viewers: [] } });

    await screen.findByRole('button', { name: /Ver a tarefa ABC-1/ });
    expect(screen.queryByRole('button', { name: /Só minhas/ })).not.toBeInTheDocument();
  });

  it('avisa que a lista foi truncada, mostra o total real e carrega mais sem perder a seleção', async () => {
    const user = userEvent.setup();
    const more = [...ITEMS, item({ key: 'ABC-5', title: 'Quinta tarefa' })];
    const { openItems } = renderPicker();
    const limitation = 'Só as 4 mais recentes de 5 aparecem.';
    openItems.mockReset();
    openItems.mockResolvedValueOnce(feedOf(ITEMS, { total: 5, limitations: [limitation] }));
    openItems.mockResolvedValueOnce(feedOf(more, { total: 5 }));

    // A lista foi lida antes do mock acima; relê pelo botão Atualizar para a leitura truncada entrar.
    expect(await screen.findByRole('button', { name: /Ver a tarefa ABC-1/ })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Atualizar' }));

    expect(await screen.findByText(limitation)).toBeInTheDocument();
    expect(screen.getByText(/Mostrando as 4 mais recentes de 5/)).toBeInTheDocument();
    await check(user, 1, 2);

    await user.click(screen.getByRole('button', { name: 'Carregar mais' }));

    expect(await screen.findByRole('button', { name: /Ver a tarefa ABC-5/ })).toBeInTheDocument();
    expect(openItems).toHaveBeenLastCalledWith('p-1', 100);
    expect(screen.getByText('2 tarefas marcadas')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Carregar mais' })).not.toBeInTheDocument();
  });

  it('quando o motor já entregou o teto, diz que o resto está fora em vez de oferecer carregar mais', async () => {
    const many = Array.from({ length: 100 }, (_, index) => item({ key: `ABC-${index + 1}`, title: `T${index + 1}` }));
    renderPicker({ items: many, feed: { total: 140 } });

    expect(await screen.findByText(/o Spock não traz mais que isso por vez/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Carregar mais' })).not.toBeInTheDocument();
  });

  it('mostra só os selos que têm dado: PR, bloqueio, ambiente de tarefa e execução', async () => {
    const items = [
      item({
        key: 'ABC-1',
        title: 'Com PR',
        blockedBy: ['ABC-9'],
        pullRequest: { source: 'github', number: '12', title: 'ABC-1', state: 'open', url: 'https://example.test/12' }
      }),
      item({ key: 'ABC-2', title: 'Com ambiente' }),
      item({ key: 'ABC-3', title: 'Com execução' }),
      item({ key: 'ABC-4', title: 'Sem nada' })
    ];
    renderPicker({
      items,
      api: {
        signals: {
          workspaces: vi
            .fn()
            .mockResolvedValue([workspace('spock/feat/ABC-2-frete'), workspace('spock/feat/ABC-44-outra')]),
          runs: vi.fn().mockResolvedValue([
            {
              integrationId: 'i-1',
              provider: 'jira',
              kind: 'issues',
              externalId: 'ABC-3',
              available: true,
              title: null,
              status: null,
              statusCategory: null,
              runs: [{ runId: 'r-1', kind: 'agent', state: 'completed', startedAt: daysAgo(1) }]
            }
          ]),
          pipeline: vi.fn().mockResolvedValue([
            {
              taskId: 't-1',
              key: 'ABC-2',
              kind: 'feature',
              risk: 'medium',
              status: 'open',
              currentStep: 'plan',
              branch: null,
              pullRequest: null,
              requiredDone: 2,
              requiredTotal: 8,
              updatedAt: '2026-12-12T10:00:00Z'
            }
          ])
        }
      }
    });

    const card = (key: string) => screen.findByRole('button', { name: new RegExp(`^Ver a tarefa ${key}:`) });
    expect(within(await card('ABC-1')).getByText('PR #12 aberto')).toBeInTheDocument();
    expect(within(await card('ABC-1')).getByText('Bloqueada por ABC-9')).toBeInTheDocument();
    await waitFor(async () =>
      expect(within(await card('ABC-2')).getByText('Ambiente de tarefa criado')).toBeInTheDocument()
    );
    expect(within(await card('ABC-3')).getByText('Já executada no Spock')).toBeInTheDocument();
    expect(within(await card('ABC-2')).getByText('Em andamento no ciclo: plan (2 de 8 passos)')).toBeInTheDocument();
    expect(within(await card('ABC-4')).queryByText(/PR|Ambiente|executada|Bloqueada/)).not.toBeInTheDocument();
  });

  it('se as leituras de ambiente e execução falham, a lista continua e nenhum selo é inventado', async () => {
    renderPicker({
      api: {
        signals: {
          workspaces: vi.fn().mockRejectedValue(new Error('x')),
          runs: vi.fn().mockRejectedValue(new Error('x')),
          pipeline: vi.fn().mockRejectedValue(new Error('x'))
        }
      }
    });

    expect(await screen.findByRole('button', { name: /Ver a tarefa ABC-1/ })).toBeInTheDocument();
    expect(screen.queryByText(/Ambiente de tarefa criado|Já executada|no ciclo/)).not.toBeInTheDocument();
  });

  it('a prévia mostra a descrição, o tipo de cada vínculo e os componentes', async () => {
    const user = userEvent.setup();
    renderPicker({
      items: [
        item({
          key: 'ABC-1',
          title: 'Com ticket',
          description: 'Mexe em src/Billing/Invoice.cs.',
          components: ['faturamento'],
          links: [
            {
              type: 'Blocks',
              direction: 'inward',
              relation: 'is blocked by',
              key: 'ABC-9',
              title: 'Migrar',
              status: 'Em andamento'
            }
          ]
        })
      ]
    });

    await user.click(await screen.findByRole('button', { name: /^Ver a tarefa ABC-1/ }));

    const links = screen.getByRole('region', { name: 'Vínculos' });
    expect(within(links).getByText('ABC-9')).toBeInTheDocument();
    expect(within(links).getByText(/is blocked by/)).toBeInTheDocument();
    expect(screen.getByText('faturamento')).toBeInTheDocument();
    await user.click(screen.getByText('Descrição'));
    expect(screen.getByText('Mexe em src/Billing/Invoice.cs.')).toBeInTheDocument();
  });
});

describe('OpenItemsPicker · plano das tarefas selecionadas', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  const open = async (user: User, numbers: number[] = [1, 2, 3]) => {
    await check(user, ...numbers);
    await user.click(screen.getByRole('button', { name: `Planejar as ${numbers.length} selecionadas` }));
    return screen.findByRole('region', { name: 'Plano das tarefas selecionadas' });
  };

  it('manda a seleção com o ticket que o motor precisa e mostra classificação, razão e origem de cada evidência', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    const panel = within(await open(user, [1, 2, 4]));

    expect(planning.analyze).toHaveBeenCalledTimes(1);
    const [projectId, sent] = planning.analyze.mock.calls[0] as [string, { key: string; text: string }[]];
    expect(projectId).toBe('p-1');
    expect(sent.map((entry) => entry.key)).toEqual(['ABC-1', 'ABC-2', 'ABC-4']);
    expect(sent[0]?.text).toContain('src/Billing/Invoice.cs');

    expect(await panel.findByText('Versão 1')).toBeInTheDocument();
    const list = panel.getByRole('list', { name: 'Tarefas do plano' });
    expect(within(list).getAllByText('Bloqueada').length).toBeGreaterThan(0);
    expect(within(list).getByText(/Conflita com ABC-5: mexem no mesmo arquivo ou contrato\./)).toBeInTheDocument();
    // A origem da evidência é texto, não só cor.
    expect(within(list).getAllByText('Observado no projeto').length).toBeGreaterThan(0);
    expect(within(list).getAllByText(/Sem descrição/).length).toBeGreaterThan(0);
  });

  it('mostra fases, paralelismo com a razão de cada etapa e a estimativa sem inventar número', async () => {
    const user = userEvent.setup();
    renderPicker();
    const panel = within(await open(user));

    expect(await panel.findByText(/1\. Fase 1/)).toBeInTheDocument();
    expect(panel.getByText(/Até 2 tarefas ao mesmo tempo/)).toBeInTheDocument();
    expect(panel.getAllByText('Em paralelo').length).toBeGreaterThan(0);
    expect(panel.getAllByText('Em sequência').length).toBeGreaterThan(0);
    const estimate = panel.getByRole('region', { name: 'Estimativa' });
    expect(within(estimate).getByText(/^Sem estimativa: /)).toBeInTheDocument();
    expect(estimate).not.toHaveTextContent(/\d+ h\b/);
    expect(panel.getByRole('region', { name: 'O que o plano não sabe' })).toBeInTheDocument();
  });

  it('a legenda explica a diferença entre fato declarado, observado e palpite', async () => {
    const user = userEvent.setup();
    renderPicker();
    const panel = within(await open(user));

    const legend = await panel.findByRole('list', { name: 'Como ler as razões do plano' });
    expect(within(legend).getByText('Palpite do Spock')).toBeInTheDocument();
    expect(within(legend).getByText(/Inferido; pode estar errado/)).toBeInTheDocument();
    expect(within(legend).getByText('Declarado no tracker')).toBeInTheDocument();
    expect(within(legend).getByText('Observado no projeto')).toBeInTheDocument();
  });

  it('tirar uma tarefa do plano pede planning.adjust da versão que está na tela e desmarca a tarefa', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    const panel = within(await open(user, [1, 2, 3]));
    await panel.findByText('Versão 1');

    await user.click(panel.getByRole('button', { name: 'Tirar ABC-3 do plano' }));

    await waitFor(() => expect(planning.adjust).toHaveBeenCalledTimes(1));
    expect(planning.adjust).toHaveBeenCalledWith('p-1', analyzed.plan.planId, 1, { add: [], remove: ['ABC-3'] });
    expect(panel.queryByText(/A seleção mudou depois desta análise/)).not.toBeInTheDocument();
    expect(await panel.findByText('Versão 2, a partir da 1')).toBeInTheDocument();
    expect(await screen.findByText('2 tarefas marcadas')).toBeInTheDocument();
    expect(await checkbox('ABC-3', 'Atualizar dependências')).not.toBeChecked();
  });

  it('se a seleção muda depois da análise, avisa e atualiza o plano com adjust (entram e saem)', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    const panel = within(await open(user, [1, 2]));
    await panel.findByText('Versão 1');

    await check(user, 4);
    await user.click(await checkbox('ABC-1', 'Corrigir arredondamento'));

    expect(
      await panel.findByText(/A seleção mudou depois desta análise: entram ABC-4; saem ABC-1/)
    ).toBeInTheDocument();
    expect(panel.getByRole('button', { name: /^Aprovar a versão/ })).toBeDisabled();

    await user.click(panel.getByRole('button', { name: 'Atualizar o plano' }));

    await waitFor(() => expect(planning.adjust).toHaveBeenCalledTimes(1));
    const call = planning.adjust.mock.calls[0] as [
      string,
      string,
      number,
      { add: { key: string }[]; remove: string[] }
    ];
    expect(call[2]).toBe(1);
    expect(call[3].add.map((entry) => entry.key)).toEqual(['ABC-4']);
    expect(call[3].remove).toEqual(['ABC-1']);
  });

  it('aprova a versão pelo hash e oferece seguir para o ciclo ou o pedido da 1ª etapa', async () => {
    const user = userEvent.setup();
    const { planning, onPick } = renderPicker();
    const panel = within(await open(user));

    await user.click(await panel.findByRole('button', { name: 'Aprovar a versão 1' }));

    expect(planning.approve).toHaveBeenCalledWith('p-1', analyzed.plan.planId, 1, analyzed.plan.contentHash);
    expect(await panel.findByText(/Plano aprovado\. O Spock registrou a versão/)).toBeInTheDocument();
    expect(panel.queryByRole('button', { name: /^Aprovar/ })).not.toBeInTheDocument();

    const firstKey = approved.plan.content.schedule.steps[0]!.items[0]!;
    expect(panel.getByRole('link', { name: `Abrir ciclo de ${firstKey}` })).toHaveAttribute(
      'href',
      `/ciclo/${firstKey}`
    );
    await user.click(panel.getByRole('button', { name: `Abrir pedido da 1ª etapa (${firstKey})` }));
    expect(onPick).toHaveBeenCalledWith(expect.objectContaining({ key: firstKey }));
  });

  it('plano aprovado pode ser acompanhado ali mesmo, na ordem do cronograma', async () => {
    const user = userEvent.setup();
    const { onFollowCycle } = renderPicker();
    const panel = within(await open(user));

    await user.click(await panel.findByRole('button', { name: 'Aprovar a versão 1' }));
    await user.click(await panel.findByRole('button', { name: 'Acompanhar aqui' }));

    const targets = onFollowCycle.mock.calls[0]![0] as { key: string; blockedBy: string | null }[];
    const keys = targets.map((target) => target.key);
    expect(keys[0]).toBe(approved.plan.content.schedule.steps[0]!.items[0]);
    expect([...keys].sort()).toEqual([...new Set(approved.plan.content.selection)].sort());
    for (const target of targets) {
      const item = approved.plan.content.items.find((candidate) => candidate.key === target.key)!;
      expect(target.blockedBy).toBe(item.classification === 'blocked' ? item.reason : null);
    }
  });

  it('recusa da aprovação aparece no painel e o plano continua na tela', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    planning.approve.mockRejectedValueOnce(
      new EngineError('PLAN_HASH_MISMATCH', 'O plano mudou desde que você o viu.')
    );
    const panel = within(await open(user));

    await user.click(await panel.findByRole('button', { name: 'Aprovar a versão 1' }));

    expect(await panel.findByText('O plano mudou desde que você o viu.')).toBeInTheDocument();
    expect(panel.getByText('Versão 1')).toBeInTheDocument();
  });

  it('plano com ciclo mostra os membros e não deixa aprovar', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    const cyclic = planFor(['ABC-1', 'ABC-2', 'ABC-3']);
    cyclic.plan.content.cycles = [
      {
        keys: ['ABC-1', 'ABC-2'],
        evidence: [{ kind: 'link', basis: 'declared', detail: 'ABC-1 bloqueia ABC-2 e vice-versa.' }]
      }
    ];
    planning.analyze.mockReturnValueOnce(Promise.resolve(cyclic));
    const panel = within(await open(user));

    expect(await panel.findByText(/ABC-1 → ABC-2/)).toBeInTheDocument();
    expect(panel.getByText('ABC-1 bloqueia ABC-2 e vice-versa.')).toBeInTheDocument();
    expect(panel.getByRole('button', { name: 'Aprovar a versão 1' })).toBeDisabled();
  });

  it('erro na análise mostra o motivo do motor e permite tentar de novo', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    planning.analyze.mockRejectedValueOnce(new EngineError('PARAM_INVALID', "'items' passa de 100 itens."));
    const panel = within(await open(user));

    expect(await panel.findByText("'items' passa de 100 itens.")).toBeInTheDocument();
    await user.click(panel.getByRole('button', { name: 'Tentar de novo' }));

    expect(await panel.findByText('Versão 1')).toBeInTheDocument();
    expect(planning.analyze).toHaveBeenCalledTimes(2);
  });

  it('falha ao ajustar volta ao plano anterior, que continua valendo', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    planning.adjust.mockRejectedValueOnce(
      new EngineError('PLAN_VERSION_CONFLICT', 'Existe uma versão mais nova deste plano.')
    );
    const panel = within(await open(user));
    await panel.findByText('Versão 1');

    await user.click(panel.getByRole('button', { name: 'Tirar ABC-3 do plano' }));

    expect(await panel.findByText('Existe uma versão mais nova deste plano.')).toBeInTheDocument();
    expect(screen.getByText('3 tarefas marcadas')).toBeInTheDocument();
    await user.click(panel.getByRole('button', { name: 'Voltar ao plano anterior' }));
    expect(panel.getByText('Versão 1')).toBeInTheDocument();
  });

  it('enquanto analisa mostra o carregando e o painel fecha sem perder a seleção', async () => {
    const user = userEvent.setup();
    const { planning } = renderPicker();
    let release: (value: Outcome) => void = () => undefined;
    planning.analyze.mockReturnValueOnce(new Promise<Outcome>((resolve) => (release = resolve)));
    const panel = await open(user);

    expect(within(panel).getByText('Analisando as tarefas selecionadas…')).toBeInTheDocument();
    expect(panel).toHaveAttribute('aria-busy', 'true');
    release(planFor(['ABC-1', 'ABC-2', 'ABC-3']));
    expect(await within(panel).findByText('Versão 1')).toBeInTheDocument();

    await user.click(within(panel).getByRole('button', { name: 'Fechar o plano' }));
    expect(screen.queryByRole('region', { name: 'Plano das tarefas selecionadas' })).not.toBeInTheDocument();
    expect(screen.getByText('3 tarefas marcadas')).toBeInTheDocument();
  });

  it('nenhuma execução é iniciada: o painel só planeja e aprova', async () => {
    const user = userEvent.setup();
    const { onPick } = renderPicker();
    await open(user);

    expect(onPick).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: /Executar|Iniciar/ })).not.toBeInTheDocument();
  });
});

describe('OpenItemsPicker · a lista que volta', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  const rowOf = (n: number) => screen.findByRole('button', { name: `Ver a tarefa ${ABC(n).key}: ${ABC(n).title}` });

  it('o plano aberto e a tarefa em prévia voltam como foram deixados, com a seleção', async () => {
    const user = userEvent.setup();
    const memory = newMemory();
    const first = renderPicker({ memory });
    await check(user, 1, 2);
    await user.click(await screen.findByRole('button', { name: 'Planejar as 2 selecionadas' }));
    await screen.findByRole('region', { name: 'Plano das tarefas selecionadas' });
    await user.click(await rowOf(3));
    first.unmount();

    const second = renderPicker({ memory });

    expect(await screen.findByRole('region', { name: 'Plano das tarefas selecionadas' })).toBeInTheDocument();
    expect(await rowOf(3)).toHaveAttribute('aria-current', 'true');
    expect(await screen.findByRole('complementary', { name: 'Prévia da tarefa' })).toBeInTheDocument();
    expect(screen.getByText('2 tarefas marcadas')).toBeInTheDocument();
    // Reabrir só pede a mesma análise: o motor devolve a que já existe, sem duplicar.
    await waitFor(() => expect(second.planning.analyze).toHaveBeenCalledTimes(1));
  });

  it('fechar o plano e a prévia também é lembrado', async () => {
    const user = userEvent.setup();
    const memory = newMemory();
    const first = renderPicker({ memory });
    await check(user, 1, 2);
    await user.click(await screen.findByRole('button', { name: 'Planejar as 2 selecionadas' }));
    const panel = within(await screen.findByRole('region', { name: 'Plano das tarefas selecionadas' }));
    await user.click(panel.getByRole('button', { name: 'Fechar o plano' }));
    first.unmount();

    renderPicker({ memory });

    expect(await screen.findByText('2 tarefas marcadas')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Plano das tarefas selecionadas' })).not.toBeInTheDocument();
    expect(screen.queryByRole('complementary', { name: 'Prévia da tarefa' })).not.toBeInTheDocument();
  });

  it('um plano guardado cuja seleção sumiu não reabre depois, ao marcar outra tarefa', async () => {
    const user = userEvent.setup();
    const memory = newMemory();
    memory.view.set({ planOpen: true, previewKey: null });
    renderPicker({ memory });

    expect(await screen.findByText('Nenhuma tarefa marcada')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Plano das tarefas selecionadas' })).not.toBeInTheDocument();

    await check(user, 1);
    expect(screen.queryByRole('region', { name: 'Plano das tarefas selecionadas' })).not.toBeInTheDocument();
    expect(memory.view.get().planOpen).toBe(false);
  });

  it('uma prévia guardada de tarefa que saiu da lista não abre nada', async () => {
    const memory = newMemory();
    memory.view.set({ planOpen: false, previewKey: 'jira:ABC-99' });
    renderPicker({ memory });

    expect(await screen.findByText('Nenhuma tarefa marcada')).toBeInTheDocument();
    expect(screen.queryByRole('complementary', { name: 'Prévia da tarefa' })).not.toBeInTheDocument();
  });
});
