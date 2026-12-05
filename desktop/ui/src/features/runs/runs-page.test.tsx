import runDetailFixture from '@contracts/fixtures/runs/run-detail.json';
import runLinkFixture from '@contracts/fixtures/runs/run-link.json';
import runListFixture from '@contracts/fixtures/runs/run-list.json';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { chooseOption } from '@/test/choose-option';
import type { RunItem } from '@/shared/schema';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import { RunsPage } from './runs-page';

const clickChip = async (group: string, name: string | RegExp) => {
  await userEvent.click(within(screen.getByRole('group', { name: group })).getByRole('button', { name }));
};

const project = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const item = (overrides: Partial<RunItem>): RunItem => ({ ...(runListFixture.runs[0] as RunItem), ...overrides });

type Call = { method: string; params: Record<string, unknown> };

/** Um motor que responde só `run.list` e `run.detail`, e guarda tudo o que foi pedido. */
function engine(
  handlers: {
    list?: (params: Record<string, unknown>) => unknown;
    detail?: () => unknown;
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

const renderPage = (client: EngineClient, selected: typeof project | null = project) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <RunsPage client={client} project={selected} />
      </MemoryRouter>
    </AppProviders>
  );

const listCalls = (calls: Call[]) => calls.filter((call) => call.method === 'run.list');

describe('Execuções', () => {
  it('lista as execuções, da mais recente para a mais antiga, com o projeto e o estado', async () => {
    const { client } = engine();
    renderPage(client);

    const list = await screen.findByRole('list', { name: 'Execuções' });
    const rows = within(list).getAllByRole('button');

    expect(rows).toHaveLength(3);
    expect(rows[0]).toHaveTextContent('Pedido de engenharia');
    expect(rows[0]).toHaveTextContent('Aguardando aprovação');
    expect(rows[1]).toHaveTextContent('Falhou');
    expect(rows[2]).toHaveTextContent('Configuração aplicada');
    expect(rows[2]).toHaveTextContent('alterações aplicadas');
    expect(rows[0]).toHaveTextContent('app');
    const summary = screen.getByRole('list', { name: 'Resumo das execuções' });
    expect(within(summary).getByText('Total').nextElementSibling).toHaveTextContent('3');
    expect(within(summary).getByText('1 aguardando aprovação')).toBeTruthy();
  });

  it('pede a primeira página sem projeto e sem filtros', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await screen.findByRole('list', { name: 'Execuções' });

    expect(listCalls(calls)[0]?.params).toEqual({ limit: 25 });
  });

  it('filtra por tipo e por estado pedindo ao motor de novo', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await screen.findByRole('list', { name: 'Execuções' });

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
    await screen.findByRole('list', { name: 'Execuções' });

    await chooseOption('Tipo', 'Validação');

    expect(await screen.findByText('Nenhuma execução combina com esses filtros.')).toBeTruthy();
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
    await screen.findByRole('list', { name: 'Execuções' });

    await clickChip('Filtrar por projeto', /^Só /);
    await waitFor(() =>
      expect(listCalls(withProject.calls).at(-1)?.params).toMatchObject({ projectId: project.projectId })
    );
    expect(screen.getByText(/Loja: acompanhe chats, agentes, rotinas e pedidos/)).toBeTruthy();
    unmount();

    renderPage(engine().client, null);
    await screen.findByRole('list', { name: 'Execuções' });
    expect(screen.queryByRole('button', { name: /^Só / })).toBeNull();
  });

  it('carrega mais com o cursor e esconde o botão quando acabou', async () => {
    const first = { ...runListFixture, runs: runListFixture.runs.slice(0, 2), nextCursor: 'cursor-1' };
    const second = { ...runListFixture, runs: runListFixture.runs.slice(2), nextCursor: null };
    const { client, calls } = engine({ list: (params) => (params.cursor === 'cursor-1' ? second : first) });
    renderPage(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Carregar mais' }));

    await waitFor(() =>
      expect(within(screen.getByRole('list', { name: 'Execuções' })).getAllByRole('button')).toHaveLength(3)
    );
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

    expect(await screen.findByRole('list', { name: 'Execuções' })).toBeTruthy();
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

    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');

    expect(rows[0]).toHaveTextContent('Interrompida');
    expect(rows[1]).toHaveTextContent('Em execução');
  });
});

describe('Execuções · busca no histórico', () => {
  it('a busca acha pelo motivo, sem acento, e diz quantas das carregadas combinam', async () => {
    renderPage(engine().client);
    await screen.findByRole('list', { name: 'Execuções' });

    await userEvent.type(screen.getByLabelText('Buscar nas execuções'), 'RUNTIME');

    const rows = within(screen.getByRole('list', { name: 'Execuções' })).getAllByRole('button');
    expect(rows).toHaveLength(1);
    expect(rows[0]).toHaveTextContent('Falhou');
    expect(screen.getByText(/1 de 3 execuções carregadas combinam com a busca/)).toBeTruthy();
  });

  it('avisa que as execuções ainda não carregadas não entram na busca', async () => {
    const first = { ...runListFixture, runs: runListFixture.runs.slice(0, 2), nextCursor: 'cursor-1' };
    renderPage(engine({ list: () => first }).client);
    await screen.findByRole('list', { name: 'Execuções' });

    await userEvent.type(screen.getByLabelText('Buscar nas execuções'), 'falhou');

    expect(await screen.findByText(/as mais antigas só entram na busca depois de carregadas/)).toBeTruthy();
  });

  it('sem nenhuma que combine, diz isso, e a busca não pede nada ao motor', async () => {
    const { client, calls } = engine();
    renderPage(client);
    await screen.findByRole('list', { name: 'Execuções' });
    const before = listCalls(calls).length;

    await userEvent.type(screen.getByLabelText('Buscar nas execuções'), 'inexistente');

    expect(await screen.findByText('Nenhuma execução carregada combina com a busca.')).toBeTruthy();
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
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');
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

  it('uma execução que terminou bem não oferece tentar de novo nem relatório', async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');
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
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');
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
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');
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

    expect(new Set(calls.map((call) => call.method))).toEqual(new Set(['run.list', 'run.detail']));
  });

  it('o Esc fecha o painel e o foco volta para a linha que o abriu', async () => {
    const { row } = await openFirstApplied();
    await screen.findByRole('dialog');

    await userEvent.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() => expect(row).toHaveFocus());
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
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');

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
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');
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
    await screen.findByRole('list', { name: 'Execuções' });

    await chooseOption('Tipo', 'Pergunta ao assistente');

    await waitFor(() => expect(listCalls(calls).at(-1)?.params).toMatchObject({ kinds: ['assistant'] }));
  });

  it('só oferece o acompanhamento de quem anda agora ou espera aprovação', async () => {
    const harness = engine();
    renderPage(harness.client);
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');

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
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');

    await userEvent.click(rows[2]!);

    const panel = await screen.findByRole('dialog');
    expect(await within(panel).findByRole('alert')).toBeTruthy();
  });
});

describe('Execuções · itens de trabalho', () => {
  const openDetail = async (harness = engine()) => {
    renderPage(harness.client);
    const rows = within(await screen.findByRole('list', { name: 'Execuções' })).getAllByRole('button');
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
