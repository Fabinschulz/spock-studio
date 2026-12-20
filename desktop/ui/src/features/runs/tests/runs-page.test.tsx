import runDetailFixture from '@contracts/fixtures/runs/run-detail.json';
import runLinkFixture from '@contracts/fixtures/runs/run-link.json';
import runListFixture from '@contracts/fixtures/runs/run-list.json';
import runOutcomesFixture from '@contracts/fixtures/runs/run-outcomes.json';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { chooseOption } from '@/test/choose-option';
import type { RunItem } from '@/shared/schema';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { RunsPage } from '../runs-page';

const clickChip = async (group: string, name: string | RegExp) => {
  await userEvent.click(within(screen.getByRole('group', { name: group })).getByRole('button', { name }));
};

const project = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const item = (overrides: Partial<RunItem>): RunItem => ({ ...(runListFixture.runs[0] as RunItem), ...overrides });

type Call = { method: string; params: Record<string, unknown> };

/** Um motor que responde só `run.list`, `run.detail`, `run.outcomes` e as ligações, e guarda tudo o que foi pedido. */
function engine(
  handlers: {
    list?: (params: Record<string, unknown>) => unknown;
    detail?: () => unknown;
    outcomes?: (params: Record<string, unknown>) => unknown;
    link?: (params: Record<string, unknown>) => unknown;
    unlink?: (params: Record<string, unknown>) => unknown;
  } = {}
) {
  const calls: Call[] = [];
  const client = {
    request: vi.fn(
      async (method: string, params: Record<string, unknown>, schema: { parse(value: unknown): unknown }) => {
        calls.push({ method, params });
        if (method === 'run.list') return schema.parse(handlers.list ? handlers.list(params) : runListFixture);
        if (method === 'run.outcomes') {
          return schema.parse(handlers.outcomes ? handlers.outcomes(params) : runOutcomesFixture);
        }
        if (method === 'run.detail') return schema.parse(handlers.detail ? handlers.detail() : runDetailFixture);
        if (method === 'run.link') return schema.parse(handlers.link ? handlers.link(params) : runLinkFixture);
        if (method === 'run.unlink') return schema.parse(handlers.unlink ? handlers.unlink(params) : { links: [] });
        throw new Error(`Método inesperado: ${method}`);
      }
    ),
    onEvent: vi.fn()
  } as unknown as EngineClient;
  return { client, calls };
}

const renderPage = (client: EngineClient, selected: typeof project | null = project, url = '/execucoes') =>
  render(
    <AppProviders>
      <MemoryRouter initialEntries={[url]}>
        <RunsPage client={client} project={selected} />
      </MemoryRouter>
    </AppProviders>
  );

const TABLE = { name: /^Execuções/ };
const findTable = () => screen.findByRole('table', TABLE);
/** As linhas de dados, sem a do cabeçalho. */
const rowsOf = (table: HTMLElement) => within(table).getAllByRole('row').slice(1);

const listCalls = (calls: Call[]) => calls.filter((call) => call.method === 'run.list');

describe('Execuções', () => {
  it('lista as execuções, da mais recente para a mais antiga, com o projeto e o estado', async () => {
    const { client } = engine();
    renderPage(client);

    const rows = rowsOf(await findTable());

    expect(rows).toHaveLength(3);
    expect(rows[0]).toHaveTextContent('Pedido de engenharia');
    expect(rows[0]).toHaveTextContent('Aguardando aprovação');
    expect(rows[1]).toHaveTextContent('Falhou');
    expect(rows[2]).toHaveTextContent('Configuração aplicada');
    expect(rows[2]).toHaveTextContent('Alterações aplicadas');
    expect(rows[0]).toHaveTextContent('app');
    const summary = screen.getByRole('list', { name: 'Resumo das execuções' });
    expect(within(summary).getByText('Total').nextElementSibling).toHaveTextContent('3');
    expect(within(summary).getByText('1 aguardando aprovação')).toBeTruthy();
  });

  describe('evolução do resultado', () => {
    const outcomesCalls = (calls: Call[]) => calls.filter((call) => call.method === 'run.outcomes');

    const day = (start: string, completed: number, completedWithLimitations = 0, failed = 0) => ({
      start,
      completed,
      completedWithLimitations,
      failed
    });

    const twelve = {
      ...runOutcomesFixture,
      totals: { finished: 12, completed: 9, completedWithLimitations: 1, failed: 2 },
      buckets: [day('2026-12-01', 3, 1), day('2026-12-02', 0), day('2026-12-03', 4, 0, 1), day('2026-12-04', 2, 0, 1)]
    };

    it('diz quantas execuções terminadas faltam em vez de desenhar barras, com a contagem do motor', async () => {
      const { client } = engine();
      renderPage(client);
      await findTable();

      expect(await screen.findByText(/há 5, faltam 5/)).toBeVisible();
      expect(screen.queryByRole('figure')).not.toBeInTheDocument();
    });

    it('com dez ou mais terminadas em dois dias desenha o gráfico, mesmo que a lista tenha só três execuções', async () => {
      const { client } = engine({ outcomes: () => twelve });
      renderPage(client);
      await findTable();

      expect(await screen.findByRole('figure')).toHaveAccessibleName(/Resultado de 12 execuções terminadas por dia/);
      expect(screen.queryByText(/Considera só as execuções já carregadas/)).not.toBeInTheDocument();
    });

    it('pede ao motor sem projeto e sem tipo, só com o fuso de quem usa a tela', async () => {
      const { client, calls } = engine();
      renderPage(client);
      await findTable();

      await waitFor(() => expect(outcomesCalls(calls)).toHaveLength(1));
      expect(outcomesCalls(calls)[0]?.params).toEqual({ utcOffsetMinutes: -new Date().getTimezoneOffset() });
    });

    it('usa o mesmo projeto, tipo e período da lista', async () => {
      const { client, calls } = engine();
      renderPage(client);
      await findTable();

      await clickChip('Filtrar por projeto', /^Só /);
      await chooseOption('Tipo', 'Pedido de engenharia');
      await clickChip('Período', 'Últimos 7 dias');

      await waitFor(() =>
        expect(outcomesCalls(calls).at(-1)?.params).toMatchObject({
          projectId: project.projectId,
          kinds: ['workflow'],
          from: expect.any(String)
        })
      );
      const from = Date.parse(String(outcomesCalls(calls).at(-1)?.params.from));
      expect(Date.now() - from).toBeGreaterThan(6.9 * 86_400_000);
      expect(Date.now() - from).toBeLessThan(7.1 * 86_400_000);
    });

    it('com um estado escolhido não pergunta nada ao motor e explica', async () => {
      const { client, calls } = engine();
      renderPage(client);
      await findTable();
      await waitFor(() => expect(outcomesCalls(calls)).toHaveLength(1));

      await chooseOption('Estado', 'Falhou');

      expect(await screen.findByText(/tire o filtro de estado/)).toBeVisible();
      expect(outcomesCalls(calls)).toHaveLength(1);
    });

    it('uma falha na leitura do resultado não derruba a lista e deixa tentar de novo', async () => {
      let attempts = 0;
      const { client } = engine({
        outcomes: () => {
          attempts += 1;
          if (attempts === 1) throw new EngineError('INTERNAL', 'O motor não respondeu.');
          return twelve;
        }
      });
      renderPage(client);

      expect(await findTable()).toBeVisible();
      const section = screen.getByRole('region', { name: 'Evolução do resultado' });
      await userEvent.click(await within(section).findByRole('button', { name: /Tentar de novo/ }));

      expect(await screen.findByRole('figure')).toBeVisible();
    });

    it('Atualizar lê a lista e o resultado de novo', async () => {
      const { client, calls } = engine();
      renderPage(client);
      await findTable();
      await waitFor(() => expect(outcomesCalls(calls)).toHaveLength(1));

      await userEvent.click(screen.getByRole('button', { name: /Atualizar/ }));

      await waitFor(() => expect(outcomesCalls(calls)).toHaveLength(2));
    });

    it('avisa que efeito e busca valem só para o histórico', async () => {
      const { client } = engine();
      renderPage(client, project, '/execucoes?busca=runtime');
      await findTable();

      expect(await screen.findByText(/valem só para o histórico abaixo/)).toBeVisible();
    });
  });

  it('pede a primeira página sem projeto e sem filtros', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await findTable();

    expect(listCalls(calls)[0]?.params).toEqual({ limit: 25 });
  });

  it('filtra por tipo e por estado pedindo ao motor de novo', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await findTable();

    await chooseOption('Tipo', 'Pedido de engenharia');
    await waitFor(() => expect(listCalls(calls).at(-1)?.params).toMatchObject({ kinds: ['workflow'] }));

    await chooseOption('Estado', 'Falhou');
    await waitFor(() =>
      expect(listCalls(calls).at(-1)?.params).toMatchObject({ kinds: ['workflow'], states: ['failed'] })
    );
  });

  it('diz que nada combina quando o filtro não traz execuções', async () => {
    const { client } = engine({
      list: (params) =>
        params.kinds ? { runs: [], nextCursor: null, summary: runListFixture.summary } : runListFixture
    });
    renderPage(client);
    await findTable();

    await chooseOption('Tipo', 'Validação');

    expect(await screen.findByText('Nenhuma execução combina com esses filtros.')).toBeTruthy();
    expect(screen.queryByRole('table', TABLE)).toBeNull();
  });

  it('na primeira vez, sem filtro, explica de onde as execuções vêm', async () => {
    const { client } = engine({
      list: () => ({ runs: [], nextCursor: null, summary: runListFixture.summary })
    });
    renderPage(client);

    expect(await screen.findByText(/Nenhuma execução ainda/)).toBeTruthy();
    expect(screen.queryByText(/combina com esses filtros/)).toBeNull();
  });

  it('só oferece o escopo do projeto quando há um projeto aberto, e o usa no pedido', async () => {
    const withProject = engine();
    const { unmount } = renderPage(withProject.client);
    await findTable();

    await clickChip('Filtrar por projeto', /^Só /);
    await waitFor(() =>
      expect(listCalls(withProject.calls).at(-1)?.params).toMatchObject({ projectId: project.projectId })
    );
    expect(screen.getByText(/Histórico de Loja/)).toBeTruthy();
    unmount();

    renderPage(engine().client, null);
    await findTable();
    expect(screen.queryByRole('button', { name: /^Só / })).toBeNull();
  });

  it('carrega mais com o cursor e esconde o botão quando acabou', async () => {
    const first = { ...runListFixture, runs: runListFixture.runs.slice(0, 2), nextCursor: 'cursor-1' };
    const second = { ...runListFixture, runs: runListFixture.runs.slice(2), nextCursor: null };
    const { client, calls } = engine({ list: (params) => (params.cursor === 'cursor-1' ? second : first) });
    renderPage(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Carregar mais' }));

    await waitFor(() => expect(rowsOf(screen.getByRole('table', TABLE))).toHaveLength(3));
    expect(listCalls(calls).at(-1)?.params).toMatchObject({ cursor: 'cursor-1' });
    expect(screen.queryByRole('button', { name: 'Carregar mais' })).toBeNull();
  });

  it('um filtro novo descarta as páginas carregadas e começa de novo', async () => {
    const first = { ...runListFixture, runs: runListFixture.runs.slice(0, 2), nextCursor: 'cursor-1' };
    const { client, calls } = engine({ list: () => first });
    renderPage(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Carregar mais' }));

    await chooseOption('Tipo', 'Configuração aplicada');

    await waitFor(() => expect(listCalls(calls).at(-1)?.params).not.toHaveProperty('cursor'));
    expect(listCalls(calls).at(-1)?.params).toMatchObject({ kinds: ['apply'] });
  });

  it('mostra a falha explicada e tenta de novo', async () => {
    let failing = true;
    const { client } = engine({
      list: () => {
        if (failing) throw new Error('motor fora');
        return runListFixture;
      }
    });
    renderPage(client);

    expect(await screen.findByRole('alert')).toBeTruthy();
    failing = false;
    await userEvent.click(screen.getByRole('button', { name: /Tentar de novo/ }));

    expect(await findTable()).toBeTruthy();
  });

  it('uma execução andando mas sem ninguém executando aparece como interrompida', async () => {
    const { client } = engine({
      list: () => ({
        ...runListFixture,
        runs: [
          item({ runId: 'run-9', state: 'running', live: false, interrupted: true }),
          item({ runId: 'run-8', state: 'running', live: true, interrupted: false })
        ]
      })
    });
    renderPage(client);

    const rows = rowsOf(await findTable());

    // A que anda fica no topo; a interrompida parou e entra na ordem comum.
    expect(rows[0]).toHaveTextContent('Em execução');
    expect(rows[1]).toHaveTextContent('Interrompida');
  });
});

describe('Execuções · busca no histórico', () => {
  it('a busca acha pelo motivo, sem acento, e diz quantas das carregadas combinam', async () => {
    renderPage(engine().client);
    await findTable();

    await userEvent.type(screen.getByLabelText('Buscar nas execuções'), 'RUNTIME');

    const rows = rowsOf(screen.getByRole('table', TABLE));
    expect(rows).toHaveLength(1);
    expect(rows[0]).toHaveTextContent('Falhou');
    expect(screen.getByText(/1 de 3 execuções carregadas combinam com os filtros/)).toBeTruthy();
  });

  it('avisa que as execuções ainda não carregadas não entram na busca', async () => {
    const first = { ...runListFixture, runs: runListFixture.runs.slice(0, 2), nextCursor: 'cursor-1' };
    renderPage(engine({ list: () => first }).client);
    await findTable();

    await userEvent.type(screen.getByLabelText('Buscar nas execuções'), 'falhou');

    expect(await screen.findByText(/as mais antigas só entram nesses filtros depois de carregadas/)).toBeTruthy();
  });

  it('sem nenhuma que combine, diz isso, e a busca não pede nada ao motor', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await findTable();
    const before = listCalls(calls).length;

    await userEvent.type(screen.getByLabelText('Buscar nas execuções'), 'inexistente');

    expect(await screen.findByText('Nenhuma execução carregada combina com esses filtros.')).toBeTruthy();
    expect(listCalls(calls)).toHaveLength(before);
  });
});

describe('Execuções · investigar uma falha', () => {
  // Só o que identifica a execução que falhou: no item da lista `operations` e `pending` são contagens, no detalhe, listas.
  const failedDetail = () => ({
    ...runDetailFixture,
    runId: runListFixture.runs[1]!.runId,
    kind: runListFixture.runs[1]!.kind,
    state: runListFixture.runs[1]!.state,
    error: runListFixture.runs[1]!.error,
    steps: [
      { id: 's1', title: 'Ler o projeto', status: 'completed', detail: null },
      { id: 's2', title: 'Gerar o plano', status: 'failed', detail: 'sem resposta do modelo' }
    ]
  });

  const openFailed = async () => {
    const harness = engine({ detail: failedDetail });
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    await userEvent.click(rows[1]!);
    return { ...harness, panel: await screen.findByRole('dialog') };
  };

  it('mostra o passo que falhou, o motivo e leva à tela onde se tenta de novo', async () => {
    const { panel } = await openFailed();

    expect(await within(panel).findByRole('heading', { name: 'Onde falhou' })).toBeTruthy();
    const where = within(panel).getByRole('heading', { name: 'Onde falhou' }).closest('section')!;
    expect(where).toHaveTextContent('Gerar o plano: sem resposta do modelo');
    expect(within(panel).getByText('O runtime de IA não respondeu.')).toBeTruthy();
    expect(within(panel).getByRole('link', { name: 'Tentar de novo em Pedidos' })).toHaveAttribute('href', '/pedido');
  });

  it('copia o relatório para o suporte, sem o nome do projeto', async () => {
    const user = userEvent.setup();
    const { panel } = await openFailed();

    await user.click(await within(panel).findByRole('button', { name: 'Copiar relatório' }));

    expect(await within(panel).findByText(/Relatório copiado/)).toBeTruthy();
    const copied = await navigator.clipboard.readText();
    expect(copied).toContain('Passo que falhou: Gerar o plano (sem resposta do modelo)');
    expect(copied).toContain('Motivo: O runtime de IA não respondeu.');
    expect(copied).not.toContain('Loja');
  });

  it('sem uso de modelo, o indicador "Modelo" diz "Sem dado" (singular), e não "Sem dados"', async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    await userEvent.click(rows[2]!);
    const panel = await screen.findByRole('dialog');
    await within(panel).findByText('CLAUDE.md');

    const model = within(panel).getByText('Modelo').closest('li')!;
    expect(model).toHaveTextContent('Sem dado');
    expect(model).not.toHaveTextContent('Sem dados');
  });

  it('uma execução que terminou bem não oferece tentar de novo nem relatório', async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    await userEvent.click(rows[2]!);
    const panel = await screen.findByRole('dialog');
    await within(panel).findByText('CLAUDE.md');

    expect(within(panel).queryByRole('link', { name: /Tentar de novo/ })).toBeNull();
    expect(within(panel).queryByRole('button', { name: 'Copiar relatório' })).toBeNull();
    expect(within(panel).queryByRole('heading', { name: 'Onde falhou' })).toBeNull();
  });
});

describe('Execuções · quem aprovou a ação', () => {
  const action = (id: string, extra: Record<string, unknown>) => ({
    id,
    kind: 'file.write',
    summary: `Registrar ${id}`,
    target: `.spock/decisions/${id}.md`,
    status: 'executed',
    ...extra
  });

  it('diz se a ação foi aprovada por regra, e qual, ou por você', async () => {
    const detail = () => ({
      ...runDetailFixture,
      actions: [
        action('act-regra', { approvedBy: 'rule', ruleId: 'rul-0123456789ab' }),
        action('act-pessoa', { approvedBy: 'person' }),
        action('act-antiga', { status: 'skipped' })
      ]
    });
    const harness = engine({ detail });
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    await userEvent.click(rows[2]!);
    const panel = await screen.findByRole('dialog');

    const byRule = (await within(panel).findByText('Registrar act-regra')).closest('li')!;
    expect(byRule).toHaveTextContent('aprovada pela regra "sempre permitir" rul-0123456789ab');
    expect(within(panel).getByText('Registrar act-pessoa').closest('li')).toHaveTextContent('aprovada por você');
    expect(within(panel).getByText('Registrar act-antiga').closest('li')).not.toHaveTextContent('aprovada por');
  });
});

describe('Execuções · detalhe', () => {
  const openFirstApplied = async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    const row = rows[2]!;
    await userEvent.click(row);
    return { ...harness, row };
  };

  it('abre o detalhe num painel com o que mudou, os passos e as verificações', async () => {
    const { calls } = await openFirstApplied();

    const panel = await screen.findByRole('dialog');
    expect(await within(panel).findByText('CLAUDE.md')).toBeTruthy();
    expect(within(panel).getByText('Aplicar')).toBeTruthy();
    expect(within(panel).getByText(/obrigatória/)).toBeTruthy();
    expect(within(panel).getByRole('heading', { name: 'Resumo da entrega' })).toBeTruthy();
    expect(within(panel).getByText('Criou 1 arquivo. 1 passo concluído de 1.')).toBeTruthy();
    expect(within(panel).getByText('1 de 1 verificação passou.')).toBeTruthy();
    expect(within(panel).getByText('Nada ficou de fora.')).toBeTruthy();
    expect(calls.find((call) => call.method === 'run.detail')?.params).toEqual({
      projectId: 'p-000000000001',
      runId: 'run-1'
    });
  });

  it('abrir o detalhe só lê: nenhum método que dispare, reverta ou valide é chamado', async () => {
    const { calls } = await openFirstApplied();
    await screen.findByRole('dialog');

    expect(new Set(calls.map((call) => call.method))).toEqual(new Set(['run.list', 'run.outcomes', 'run.detail']));
  });

  it('o Esc fecha o painel e o foco volta para a linha que o abriu', async () => {
    const { row } = await openFirstApplied();
    await screen.findByRole('dialog');

    await userEvent.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() => expect(within(row).getByRole('button')).toHaveFocus());
  });

  it('o botão fechar também fecha o painel', async () => {
    await openFirstApplied();
    await screen.findByRole('dialog');

    await userEvent.click(screen.getByRole('button', { name: 'Fechar o detalhe' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('uma falha mostra o motivo e o próximo passo', async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = rowsOf(await findTable());

    await userEvent.click(rows[1]!);

    const panel = await screen.findByRole('dialog');
    expect(within(panel).getByText('O runtime de IA não respondeu.')).toBeTruthy();
    expect(within(panel).getByText(/nada foi aplicado/)).toBeTruthy();
  });

  it('uma pergunta ao assistente que falhou diz como tentar de novo, sem falar de alterações', async () => {
    const asked = item({
      runId: 'ask-1',
      kind: 'assistant',
      state: 'failed',
      error: 'MODEL_NOT_CONFIGURED',
      canRevert: false
    });
    const harness = engine({ list: () => ({ ...runListFixture, runs: [asked] }) });
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    expect(rows[0]).toHaveTextContent('Pergunta ao assistente');

    await userEvent.click(rows[0]!);

    const panel = await screen.findByRole('dialog');
    expect(within(panel).getByText(/A pergunta não foi respondida/)).toBeTruthy();
    expect(within(panel).getByText('MODEL_NOT_CONFIGURED')).toBeTruthy();
    expect(within(panel).queryByText(/nada foi aplicado/)).toBeNull();
  });

  it('o filtro de tipo oferece a pergunta ao assistente', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await findTable();

    await chooseOption('Tipo', 'Pergunta ao assistente');

    await waitFor(() => expect(listCalls(calls).at(-1)?.params).toMatchObject({ kinds: ['assistant'] }));
  });

  it('só oferece o acompanhamento de quem anda agora ou espera aprovação', async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = rowsOf(await findTable());

    await userEvent.click(rows[0]!);
    const waiting = await screen.findByRole('dialog');
    expect(within(waiting).getByRole('link', { name: 'Abrir a execução' })).toHaveAttribute('href', '/execucao/run-3');
    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    await userEvent.click(rows[2]!);
    const finished = await screen.findByRole('dialog');
    expect(within(finished).queryByRole('link', { name: 'Abrir a execução' })).toBeNull();
  });

  it('um detalhe que não carrega diz o que houve sem fechar o painel', async () => {
    const harness = engine({
      detail: () => {
        throw new Error('diário ilegível');
      }
    });
    renderPage(harness.client);
    const rows = rowsOf(await findTable());

    await userEvent.click(rows[2]!);

    const panel = await screen.findByRole('dialog');
    expect(await within(panel).findByRole('alert')).toBeTruthy();
  });
});

describe('Execuções · itens de trabalho', () => {
  const openDetail = async (harness = engine()) => {
    renderPage(harness.client);
    const rows = rowsOf(await findTable());
    await userEvent.click(rows[2]!);
    const panel = await screen.findByRole('dialog');
    await within(panel).findByText('CLAUDE.md');
    return { ...harness, panel };
  };

  it('sem ligação diz isso, e o botão Ligar só vale com algo digitado', async () => {
    const { panel } = await openDetail();

    expect(within(panel).getByText('Nenhum item de trabalho ligado a esta execução.')).toBeTruthy();
    expect(within(panel).getByRole('button', { name: 'Ligar' })).toBeDisabled();
  });

  it('liga pelo número, mostra o item com título e situação e limpa o campo', async () => {
    const { panel, calls } = await openDetail();

    await userEvent.type(within(panel).getByLabelText('Ligar a um item (número ou chave)'), '#41');
    await userEvent.click(within(panel).getByRole('button', { name: 'Ligar' }));

    const list = await within(panel).findByRole('list', { name: 'Itens ligados' });
    expect(list).toHaveTextContent('#41');
    expect(list).toHaveTextContent('Pagamento por Pix');
    expect(list).toHaveTextContent('GitHub');
    expect(list).toHaveTextContent('open');
    expect(calls.find((call) => call.method === 'run.link')?.params).toEqual({
      projectId: 'p-000000000001',
      runId: 'run-1',
      externalId: '#41'
    });
    expect(within(panel).getByLabelText('Ligar a um item (número ou chave)')).toHaveValue('');
  });

  it('o motor recusa um item que não foi sincronizado e a tela diz o motivo sem perder o que digitou', async () => {
    const { panel } = await openDetail(
      engine({
        link: () => {
          throw new EngineError(
            'LINK_ITEM_NOT_FOUND',
            'Nenhum item sincronizado deste projeto tem esse identificador.'
          );
        }
      })
    );

    await userEvent.type(within(panel).getByLabelText('Ligar a um item (número ou chave)'), '999');
    await userEvent.click(within(panel).getByRole('button', { name: 'Ligar' }));

    expect(await within(panel).findByRole('alert')).toHaveTextContent('Nenhum item sincronizado deste projeto');
    expect(within(panel).getByLabelText('Ligar a um item (número ou chave)')).toHaveValue('999');
  });

  it('desliga pelo botão do item, com o pedido certo', async () => {
    const detailWithLink = { ...runDetailFixture, links: runLinkFixture.links };
    const { panel, calls } = await openDetail(engine({ detail: () => detailWithLink }));

    await userEvent.click(within(panel).getByRole('button', { name: 'Desligar o item 41' }));

    await waitFor(() => expect(within(panel).queryByRole('list', { name: 'Itens ligados' })).toBeNull());
    expect(calls.find((call) => call.method === 'run.unlink')?.params).toEqual({
      projectId: 'p-000000000001',
      runId: 'run-1',
      integrationId: 'int-000000000001',
      kind: 'issues',
      externalId: '41'
    });
  });

  it('um item que saiu do recorte aparece como tal, sem título nem situação', async () => {
    const gone = { ...runLinkFixture.links[0]!, available: false, title: null, status: null, statusCategory: null };
    const { panel } = await openDetail(engine({ detail: () => ({ ...runDetailFixture, links: [gone] }) }));

    const list = within(panel).getByRole('list', { name: 'Itens ligados' });
    expect(list).toHaveTextContent('fora do recorte atual da integração');
    expect(list).not.toHaveTextContent('Pagamento por Pix');
  });
});

describe('Execuções · tabela e filtros', () => {
  const MIN = 60_000;
  const HOUR = 60 * MIN;
  // Meio-dia de hoje, fixo: com o relógio real, "3 h atrás" cai em ontem logo depois da meia-noite e o filtro "Hoje" esvazia a tabela.
  const NOON = new Date().setHours(12, 0, 0, 0);
  const ago = (ms: number) => new Date(NOON - ms).toISOString();
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'], now: NOON });
  });
  afterEach(() => {
    vi.useRealTimers();
  });
  const withRuns = (runs: RunItem[], extra: Record<string, unknown> = {}) =>
    engine({ list: () => ({ ...runListFixture, runs, nextCursor: null, ...extra }) });

  const sample = [
    item({
      runId: 'r-old',
      kind: 'apply',
      state: 'completed',
      startedAt: ago(10 * 24 * HOUR),
      finishedAt: ago(10 * 24 * HOUR - 42_000),
      changesApplied: true,
      tokens: null
    }),
    item({
      runId: 'r-fail',
      kind: 'workflow',
      state: 'failed',
      startedAt: ago(3 * HOUR),
      finishedAt: ago(3 * HOUR - 3 * MIN - 5_000),
      error: 'O runtime de IA não respondeu.',
      tokens: 12_345
    }),
    item({
      runId: 'r-live',
      kind: 'assistant',
      state: 'running',
      live: true,
      startedAt: ago(5 * MIN),
      finishedAt: null,
      tokens: null
    }),
    item({
      runId: 'r-limits',
      kind: 'workflow',
      state: 'completed_with_limitations',
      startedAt: ago(30 * MIN),
      finishedAt: ago(20 * MIN),
      notApplied: 2,
      pending: 1,
      tokens: 800
    })
  ];

  const kinds = (table: HTMLElement) => rowsOf(table).map((row) => within(row).getByRole('button').textContent);

  it('uma linha por execução, com estado, o quê, quando, duração, efeito, tokens e veredito', async () => {
    renderPage(withRuns(sample).client);
    const table = await findTable();

    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((header) => header.textContent?.replace(/[▲▼]/g, ''))
    ).toEqual(['Estado', 'O quê', 'Quando', 'Duração', 'Efeito', 'Tokens', 'Veredito']);
    const [live, limits, fail, old] = rowsOf(table);
    // Em andamento primeiro, o resto da mais nova para a mais antiga.
    expect(live).toHaveTextContent('Em execução');
    expect(live).toHaveTextContent('há 5 minutos');
    expect(within(live!).getAllByRole('cell')[2]).toHaveTextContent('5 min');
    expect(limits).toHaveTextContent('Concluído com limitações · 3 itens de fora');
    expect(limits).toHaveTextContent('10 min 00 s');
    expect(fail).toHaveTextContent('3 min 05 s');
    expect(fail).toHaveTextContent((12_345).toLocaleString('pt-BR'));
    expect(old).toHaveTextContent('42 s');
    expect(old).toHaveTextContent('Alterações aplicadas');
  });

  it('sem o dado, a coluna mostra "Sem dado", sem inventar duração, efeito nem tokens', async () => {
    renderPage(withRuns([sample[2]!]).client);
    const [row] = rowsOf(await findTable());
    const cells = within(row!).getAllByRole('cell');

    // Estado, Quando, Duração, Efeito, Tokens (o "O quê" é o cabeçalho da linha).
    expect(cells[3]).toHaveTextContent('Sem dado');
    expect(cells[4]).toHaveTextContent('Sem dado');
  });

  describe('veredito por linha', () => {
    const reviewed = item({
      runId: 'r-reviewed',
      kind: 'apply',
      state: 'completed',
      startedAt: ago(10 * MIN),
      finishedAt: ago(9 * MIN),
      verdict: { source: 'code_review', status: 'approved_with_warnings', reviewId: 'rv-antigo' }
    });
    const judged = item({
      runId: 'r-judged',
      kind: 'workflow',
      state: 'completed_with_limitations',
      startedAt: ago(20 * MIN),
      finishedAt: ago(19 * MIN),
      verdict: { source: 'judge', status: 'below_minimum' }
    });
    const none = item({
      runId: 'r-none',
      kind: 'apply',
      state: 'failed',
      startedAt: ago(30 * MIN),
      finishedAt: ago(29 * MIN),
      verdict: { source: 'code_review', status: 'none' }
    });
    const notApplicable = item({
      runId: 'r-na',
      kind: 'assistant',
      state: 'completed',
      startedAt: ago(40 * MIN),
      finishedAt: ago(39 * MIN),
      verdict: null
    });
    // Motor anterior ao campo: a chave nem existe, o que é diferente de nulo.
    const oldEngine = item({ runId: 'r-old', kind: 'apply', startedAt: ago(50 * MIN), finishedAt: ago(49 * MIN) });
    delete oldEngine.verdict;

    it('diz a fonte em cada chip e separa "sem veredito" de "não se aplica"', async () => {
      renderPage(withRuns([reviewed, judged, none, notApplicable]).client);
      const [first, second, third, fourth] = rowsOf(await findTable());

      expect(first).toHaveTextContent('Revisão de código: Aprovada com ressalvas');
      expect(second).toHaveTextContent('Avaliação por modelo: Abaixo do mínimo');
      expect(third).toHaveTextContent('Revisão de código: Sem veredito');
      expect(fourth).toHaveTextContent('Não se aplica');
      expect(fourth).not.toHaveTextContent('Sem veredito');
    });

    it('motor sem o campo não ganha texto de veredito, e a legenda diz o que a coluna cobre', async () => {
      renderPage(withRuns([oldEngine]).client);
      const [row] = rowsOf(await findTable());

      expect(row).not.toHaveTextContent(/Sem veredito|Não se aplica|Revisão de código|Avaliação por modelo/);
      expect(screen.getByText(/O veredito cobre só execuções de aplicar mudanças/)).toBeInTheDocument();
      expect(screen.getAllByText(/pela IDE ou pelo MCP não aparece/).length).toBeGreaterThan(0);
    });
  });

  describe('veredito por execução (série de uma fonte por vez)', () => {
    const reviews = (count: number) =>
      Array.from({ length: count }, (_, index) =>
        item({
          runId: `rv-${index}`,
          kind: 'apply',
          state: 'completed',
          startedAt: ago((index + 1) * MIN),
          finishedAt: ago(index * MIN),
          verdict: { source: 'code_review', status: index % 2 === 0 ? 'approved' : 'rejected' }
        })
      );
    const judged = item({
      runId: 'jd-1',
      kind: 'workflow',
      state: 'completed_with_limitations',
      startedAt: ago(90 * MIN),
      finishedAt: ago(80 * MIN),
      verdict: { source: 'judge', status: 'passed' }
    });
    const notApplicable = item({ runId: 'na-1', kind: 'assistant', startedAt: ago(95 * MIN), verdict: null });
    const noVerdict = item({
      runId: 'nv-1',
      kind: 'apply',
      startedAt: ago(96 * MIN),
      verdict: { source: 'code_review', status: 'none' }
    });

    const section = async () =>
      (await screen.findByRole('heading', { name: 'Veredito por execução' })).closest('section')!;

    it('diz que considera as execuções já carregadas e o que a fonte cobre, e abaixo do mínimo só conta', async () => {
      renderPage(withRuns([...reviews(3), judged, notApplicable, noVerdict]).client);
      const panel = await section();

      expect(panel).toHaveTextContent('Considera as 6 execuções já carregadas');
      expect(panel).toHaveTextContent('Cobre só execuções de aplicar mudanças');
      expect(panel).toHaveTextContent('pela IDE ou pelo MCP');
      expect(panel).toHaveTextContent('há 3, faltam 7');
      expect(panel).toHaveTextContent(
        '3 com veredito; 0 em que a fonte não rodou; 1 sem veredito; 1 em tipos de execução em que o veredito não se aplica; 1 com veredito só de avaliação por modelo'
      );
    });

    it('com 10 execuções com veredito vira gráfico, e o mínimo ignora as sem veredito', async () => {
      renderPage(withRuns([...reviews(10), noVerdict, notApplicable]).client);
      const panel = await section();

      expect(panel).toHaveTextContent(
        'Da pior para a melhor: Reprovada, Inconclusiva, Aprovada com ressalvas, Aprovada'
      );
      expect(panel).toHaveTextContent('a distância entre eles não mede nada');
      expect(panel).not.toHaveTextContent('faltam');
      expect(within(panel).getByRole('figure')).toBeInTheDocument();
    });

    it('escolher a avaliação por modelo troca a régua e a contagem, sem somar as fontes', async () => {
      const user = userEvent.setup();
      renderPage(withRuns([...reviews(3), judged]).client);
      const panel = await section();

      await user.click(within(panel).getByRole('combobox', { name: 'Fonte do veredito' }));
      await user.click(await screen.findByRole('option', { name: 'Avaliação por modelo' }));

      expect(panel).toHaveTextContent('Cobre só execuções de workflow');
      expect(panel).toHaveTextContent(
        '1 com veredito; 0 em que a fonte não rodou; 0 sem veredito; 0 em tipos de execução em que o veredito não se aplica; 3 com veredito só de revisão de código'
      );
      expect(panel).toHaveTextContent('há 1, faltam 9');
    });
  });

  describe('tempo típico de execuções parecidas', () => {
    const live = sample[2]!;
    const group = (overrides: Record<string, unknown>) => ({
      projectId: live.projectId,
      kind: live.kind,
      samples: 8,
      status: 'ok',
      p25Ms: 60_000,
      medianMs: 120_000,
      p75Ms: 185_000,
      ...overrides
    });
    const TEXT = 'Execuções parecidas costumam levar de 1 min 00 s a 3 min 05 s (mediana 2 min 00 s, 8 execuções)';

    it('a linha em andamento mostra a faixa típica ao lado do tempo decorrido', async () => {
      renderPage(withRuns([live, sample[1]!], { durations: [group({})] }).client);
      const [row, other] = rowsOf(await findTable());

      expect(within(row!).getAllByRole('cell')[2]).toHaveTextContent('5 min 00 s');
      expect(within(row!).getAllByRole('cell')[2]).toHaveTextContent(TEXT);
      expect(other).not.toHaveTextContent('Execuções parecidas');
    });

    it('com poucas amostras, ou sem o campo do motor, a linha não ganha nada', async () => {
      const few = withRuns([live], {
        durations: [
          group({ samples: 3, status: 'insufficient', p25Ms: undefined, medianMs: undefined, p75Ms: undefined })
        ]
      });
      const { unmount } = renderPage(few.client);
      expect(await findTable()).not.toHaveTextContent('Execuções parecidas');
      unmount();

      const older = withRuns([live], { durations: undefined });
      renderPage(older.client);
      expect(await findTable()).not.toHaveTextContent('Execuções parecidas');
    });

    it('o tempo típico de outro tipo ou outro projeto não vale para a linha', async () => {
      renderPage(withRuns([live], { durations: [group({ kind: 'apply' }), group({ projectId: 'p-outro' })] }).client);

      expect(await findTable()).not.toHaveTextContent('Execuções parecidas');
    });

    it('as páginas seguintes mantêm o tempo típico da primeira', async () => {
      const harness = engine({
        list: (params) =>
          params.cursor
            ? { ...runListFixture, runs: [sample[3]!], nextCursor: null }
            : { ...runListFixture, runs: [live], nextCursor: 'mais', durations: [group({})] }
      });
      renderPage(harness.client);
      await findTable();

      await userEvent.click(screen.getByRole('button', { name: 'Carregar mais' }));

      await waitFor(() => expect(rowsOf(screen.getByRole('table', TABLE))).toHaveLength(2));
      expect(rowsOf(screen.getByRole('table', TABLE))[0]).toHaveTextContent(TEXT);
    });

    it('a tabela com a estimativa não tem violações de acessibilidade', async () => {
      renderPage(withRuns(sample, { durations: [group({})] }).client);
      await findTable();
      await clickChip('Período', 'Últimos 30 dias');

      await expectNoA11yViolations();
    });
  });

  it('o horário completo fica no title do "quando"', async () => {
    renderPage(withRuns([sample[1]!]).client);
    const [row] = rowsOf(await findTable());

    const when = within(row!).getByText('há 3 horas');
    expect(when.closest('time')?.getAttribute('title')).toMatch(/\d{2}:\d{2}/);
  });

  it('ordena pela coluna, com aria-sort, e o clique seguinte inverte; "em andamento" não sai do topo', async () => {
    renderPage(withRuns(sample).client);
    const table = await findTable();

    await userEvent.click(within(table).getByRole('button', { name: /^Duração/ }));
    expect(within(table).getByRole('columnheader', { name: /Duração/ })).toHaveAttribute('aria-sort', 'descending');
    expect(kinds(table)).toEqual([
      'Pergunta ao assistente',
      'Pedido de engenharia',
      'Pedido de engenharia',
      'Configuração aplicada'
    ]);
    expect(rowsOf(table)[1]).toHaveTextContent('Concluído com limitações');

    await userEvent.click(within(table).getByRole('button', { name: /^Duração/ }));
    expect(within(table).getByRole('columnheader', { name: /Duração/ })).toHaveAttribute('aria-sort', 'ascending');
    expect(rowsOf(table)[0]).toHaveTextContent('Em execução');
    expect(rowsOf(table)[1]).toHaveTextContent('Configuração aplicada');
    expect(within(table).getByRole('columnheader', { name: /Quando/ })).not.toHaveAttribute('aria-sort');
  });

  it('filtra por período, mostra o chip e o "Limpar" desfaz', async () => {
    renderPage(withRuns(sample).client);
    await findTable();

    await clickChip('Período', 'Hoje');

    const active = screen.getByRole('list', { name: 'Filtros em vigor' });
    expect(within(active).getByText('Hoje')).toBeTruthy();
    expect(
      rowsOf(screen.getByRole('table', TABLE)).some((row) => row.textContent?.includes('Configuração aplicada'))
    ).toBe(false);
    expect(screen.getByText(/de 4 execuções carregadas combinam com os filtros/)).toBeTruthy();

    await userEvent.click(within(active).getByRole('button', { name: 'Limpar' }));

    expect(screen.queryByRole('list', { name: 'Filtros em vigor' })).toBeNull();
    expect(rowsOf(screen.getByRole('table', TABLE))).toHaveLength(4);
  });

  it('cada chip remove só o seu filtro', async () => {
    renderPage(withRuns(sample).client);
    await findTable();
    await clickChip('Período', 'Últimos 7 dias');
    await chooseOption('Efeito', 'Alterações aplicadas');
    expect(await screen.findByText('Nenhuma execução carregada combina com esses filtros.')).toBeTruthy();

    await userEvent.click(screen.getByRole('button', { name: 'Remover filtro: Alterações aplicadas' }));

    expect(rowsOf(await findTable())).toHaveLength(3);
    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Últimos 7 dias');
  });

  it('filtra por efeito', async () => {
    renderPage(withRuns(sample).client);
    await findTable();

    await chooseOption('Efeito', 'Alterações aplicadas');

    const rows = rowsOf(screen.getByRole('table', TABLE));
    expect(rows).toHaveLength(1);
    expect(rows[0]).toHaveTextContent('Configuração aplicada');
  });

  it('o grupo "Configurações" pede ao motor só os tipos dele, e o Tipo oferece só esses', async () => {
    const { client, calls } = withRuns(sample);
    renderPage(client);
    await findTable();

    await clickChip('Grupo de tipos', 'Configurações');

    await waitFor(() =>
      expect(listCalls(calls).at(-1)?.params).toMatchObject({ kinds: ['apply', 'validate', 'revert'] })
    );
    await userEvent.click(screen.getByRole('combobox', { name: 'Tipo' }));
    const options = within(await screen.findByRole('listbox')).getAllByRole('option');
    expect(options.map((option) => option.textContent)).toEqual([
      'Todos os tipos',
      'Configuração aplicada',
      'Validação',
      'Reversão'
    ]);
  });

  it('o filtro vem da URL e fica nela: voltar de uma execução devolve a mesma lista', async () => {
    const { client, calls } = withRuns(sample);
    renderPage(client, project, '/execucoes?estado=failed&periodo=week&ordem=what&sentido=asc');

    const table = await findTable();

    expect(listCalls(calls)[0]?.params).toMatchObject({ states: ['failed'] });
    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Últimos 7 dias');
    expect(screen.getByRole('list', { name: 'Filtros em vigor' })).toHaveTextContent('Falhou');
    expect(within(table).getByRole('columnheader', { name: /O quê/ })).toHaveAttribute('aria-sort', 'ascending');
  });

  it('limita as linhas na tela e libera o resto em "Ver mais"', async () => {
    const many = Array.from({ length: 35 }, (_, index) =>
      item({ runId: `r-${index}`, startedAt: ago((index + 1) * MIN), state: 'completed', finishedAt: ago(index * MIN) })
    );
    renderPage(withRuns(many).client);
    const table = await findTable();

    expect(rowsOf(table)).toHaveLength(30);

    await userEvent.click(screen.getByRole('button', { name: 'Ver mais 5' }));

    expect(rowsOf(screen.getByRole('table', TABLE))).toHaveLength(35);
    expect(screen.queryByRole('button', { name: /^Ver mais/ })).toBeNull();
  });

  it('pelo teclado: as setas andam entre as linhas e Enter abre o painel', async () => {
    const harness = withRuns(sample);
    renderPage(harness.client);
    const table = await findTable();
    const buttons = rowsOf(table).map((row) => within(row).getByRole('button'));

    buttons[0]!.focus();
    await userEvent.keyboard('{ArrowDown}');
    expect(buttons[1]).toHaveFocus();
    await userEvent.keyboard('{ArrowUp}{ArrowUp}');
    expect(buttons[0]).toHaveFocus();
    await userEvent.keyboard('{End}');
    expect(buttons[3]).toHaveFocus();
    await userEvent.keyboard('{Enter}');

    expect(await screen.findByRole('dialog')).toBeTruthy();
    expect(harness.calls.some((call) => call.method === 'run.detail')).toBe(true);
  });

  it('a tabela de execuções não tem violações de acessibilidade', async () => {
    renderPage(withRuns(sample).client);
    await findTable();
    await clickChip('Período', 'Últimos 30 dias');

    await expectNoA11yViolations();
  });

  it('o quadro continua à mão e respeita os filtros', async () => {
    renderPage(withRuns(sample).client);
    await findTable();
    await clickChip('Modo de visualização', 'Quadro');
    await chooseOption('Efeito', 'Alterações aplicadas');

    const board = await screen.findByRole('region', { name: 'Quadro de execuções' });

    expect(within(board).getAllByText('Configuração aplicada')).toHaveLength(1);
    expect(within(board).queryByText('Pergunta ao assistente')).toBeNull();
  });
});
