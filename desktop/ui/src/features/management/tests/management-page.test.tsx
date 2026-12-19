import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { beforeEach, describe, expect, it } from 'vitest';

import type { SelectedProject } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import linkedFixture from '@contracts/fixtures/runs/run-linked.json';
import { chooseOption } from '@/test/choose-option';
import { fakeIntegrationEngine, syncedIntegration } from '@/test/fake-integration-engine';

import { summarizeActivity } from '../domain/activity-summary';
import { ManagementPage } from '../management-page';
import { ProjectSelectionProvider } from '@/features/project-selection';

const loja: SelectedProject = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

function Where() {
  return <p data-testid="where">{useLocation().pathname}</p>;
}

const renderPage = (client: EngineClient, project: SelectedProject | null) =>
  render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <ManagementPage client={client} project={project} />
          <Where />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );

/** Só o painel da área aberta é montado: cada seção é procurada na área dela. */
const openArea = (name: string) => userEvent.click(screen.getByRole('button', { name: new RegExp(`^${name}`) }));
const areaNames = () =>
  within(screen.getByRole('complementary', { name: 'Áreas do andamento' }))
    .queryAllByRole('button')
    .map((button) => button.textContent);

const withSources = async () => {
  const engine = fakeIntegrationEngine();
  engine.seed(loja.projectId);
  const view = renderPage(engine.client, loja);
  await screen.findByRole('heading', { name: 'O que pede atenção' });
  return { engine, ...view };
};

beforeEach(() => localStorage.clear());

describe('Gestão · acompanhamento sem ferramenta', () => {
  it('pede os indicadores do período comum e troca junto com ele, para o Relatório abrir igual', async () => {
    const engine = fakeIntegrationEngine();
    renderPage(engine.client, loja);
    const metrics = () => engine.calls.filter((call) => call.method === 'management.metrics');

    await screen.findByRole('heading', { name: 'Nenhuma ferramenta vinculada' });
    expect(metrics()[0]?.params).toEqual({ projectId: loja.projectId, weeks: 8 });

    await chooseOption('Período', 'Últimas 4 semanas');

    await waitFor(() => expect(metrics().at(-1)?.params).toEqual({ projectId: loja.projectId, weeks: 4 }));
    expect(localStorage.getItem('spock.management.periodWeeks')).toBe('4');
  });

  it('sem projeto aberto não pede nada ao motor', () => {
    const engine = fakeIntegrationEngine();
    renderPage(engine.client, null);

    expect(screen.getByText(/Nenhum projeto aberto/)).toBeInTheDocument();
    expect(engine.calls).toEqual([]);
  });

  it('diz o que aparece depois de vincular, com uma ação só, e mantém as decisões', async () => {
    const engine = fakeIntegrationEngine();
    const { container } = renderPage(engine.client, loja);

    const state = (await screen.findByRole('heading', { name: 'Nenhuma ferramenta vinculada' })).closest('section')!;
    expect(state).toHaveTextContent('aparecem atividades, previsão, fluxo, marcos e riscos');
    // Sem ferramenta só restam a visão geral, que diz a falta, e as decisões, que se registram à mão.
    expect(areaNames()).toEqual(['Visão geralSem dados sincronizados', 'Decisões']);
    expect(screen.queryByRole('heading', { name: 'O que pede atenção' })).not.toBeInTheDocument();
    expect(screen.queryByText('A fazer')).not.toBeInTheDocument();
    expect(screen.getByText('O que ainda não é calculado')).toBeInTheDocument();
    for (const method of ['management.milestones', 'run.linked', 'management.riskhistory'])
      expect(engine.calls.some((call) => call.method === method)).toBe(false);

    await openArea('Decisões');
    expect(screen.getByRole('heading', { name: 'Decisões' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Registrar uma decisão' })).toBeInTheDocument();

    await openArea('Visão geral');
    await userEvent.click(screen.getByRole('button', { name: 'Vincular uma ferramenta' }));

    expect(screen.getByTestId('where')).toHaveTextContent('/integracoes');
    await expectNoA11yViolations(container);
  });
});

describe('Gestão · acompanhamento com ferramenta', () => {
  it('abre com a faixa do que pede atenção, vinda dos riscos que o motor calculou, e as cinco áreas', async () => {
    const { container } = await withSources();

    const strip = screen.getByRole('heading', { name: 'O que pede atenção' }).closest('section')!;
    expect(within(strip).getByRole('list', { name: 'Pontos de atenção do projeto' })).toHaveTextContent(
      '3 riscos ativos, 1 de gravidade alta.'
    );
    expect(strip).toHaveTextContent(/Leitura mais antiga das fontes:/);
    // A lista diz o que a leitura trouxe, e só depois dela; Entregas e Decisões não têm um número a dizer.
    expect(areaNames()).toEqual([
      'Visão geral2 pontos de atenção',
      'Entregas',
      'Riscos3 riscos ativos',
      'Decisões',
      'Fontes1 fonte vinculada'
    ]);
    expect(screen.getByRole('button', { name: /^Visão geral/ })).toHaveAttribute('aria-current', 'true');

    await expectNoA11yViolations(container);
  });

  it('lê as fontes uma vez: trocar de área não lê de novo, e trocar o período mantém a área e lê outra vez', async () => {
    const { engine } = await withSources();
    const reads = () => engine.calls.filter((call) => call.method === 'management.metrics').length;
    expect(reads()).toBe(1);

    await openArea('Riscos');
    await openArea('Entregas');
    expect(reads()).toBe(1);

    await chooseOption('Período', 'Últimas 4 semanas');
    await waitFor(() => expect(reads()).toBe(2));
    expect(await screen.findByRole('heading', { name: 'Fluxo nas últimas 4 semanas' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /^Entregas/ })).toHaveAttribute('aria-current', 'true');
  });

  it('visão geral: as contagens observadas e a previsão de entrega, com o método recolhido', async () => {
    const { engine, container } = await withSources();

    expect(screen.getByText(/a partir do que o motor sincronizou/)).toBeInTheDocument();
    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    const glance = screen.getByRole('list', { name: 'Resumo do andamento' });
    expect(glance).toHaveTextContent('Pontos de atenção');
    expect(glance).toHaveTextContent('Riscos ativos');
    expect(glance).toHaveTextContent('Fontes vinculadas');

    const activity = screen.getByRole('heading', { name: 'Atividades' }).closest('section')!;
    expect(within(activity).getByText('A fazer').nextElementSibling).toHaveTextContent('1');
    expect(within(activity).getByText('Concluídas').nextElementSibling).toHaveTextContent('1');
    expect(within(activity).queryByText('Em andamento')).not.toBeInTheDocument();
    expect(within(activity).getByText('Como as atividades são contadas')).toBeInTheDocument();

    const forecast = screen.getByRole('heading', { name: 'Previsão de entrega' }).closest('section')!;
    const issueForecast = within(forecast).getByRole('group', { name: 'Issues: 11 abertos' });
    expect(within(issueForecast).getByRole('list', { name: /Cenários de previsão/ })).toBeInTheDocument();
    expect(within(issueForecast).getByText('Confiança alta')).toBeInTheDocument();
    expect(within(issueForecast).getByText('Provável').closest('li')).toHaveTextContent('22/12/2026');
    expect(within(issueForecast).getByText('Conservador').closest('li')).toHaveTextContent('29/12/2026');
    expect(within(issueForecast).getByText(/85% até esta data/)).toBeInTheDocument();
    expect(within(forecast).getByRole('group', { name: 'Pull requests: 1 aberto' })).toHaveTextContent(
      'Sem previsão. São precisas ao menos 6 semanas de histórico'
    );
    expect(within(forecast).getByText('Como a previsão é calculada')).toBeInTheDocument();
    expect(engine.calls.every((call) => /^(integration|management|run|decision)\./.test(call.method))).toBe(true);

    await expectNoA11yViolations(container);
  });

  it('fonte vinculada e ainda não sincronizada também é ausência de dado', async () => {
    const engine = fakeIntegrationEngine();
    engine.seed(loja.projectId, {
      ...syncedIntegration,
      lastSync: null,
      items: { total: 0, byKind: {}, byStatusCategory: {}, lastSyncedAt: null }
    });
    renderPage(engine.client, loja);

    expect(await screen.findByText(/ainda não trouxeram nenhum item/)).toBeInTheDocument();
    await openArea('Fontes');
    expect(screen.getByText(/sem itens sincronizados/)).toBeInTheDocument();
  });

  it('entregas: o fluxo diz de onde vem cada número e o motivo do que não tem base', async () => {
    const { container } = await withSources();
    await openArea('Entregas');

    const flow = screen.getByRole('heading', { name: 'Fluxo nas últimas 4 semanas' }).closest('section')!;
    const issues = within(flow).getByRole('group', { name: 'Issues' });
    expect(within(issues).getByText('Entregues por semana (média)').nextElementSibling).toHaveTextContent('1,5');
    expect(within(issues).getByText('Em andamento').nextElementSibling).toHaveTextContent('1');
    // O item 7 está marcado como bloqueado: conta por rótulo, e a base diz que os vínculos não foram lidos nesta fonte.
    const blocked = within(issues).getByText('Bloqueados').closest('div')!;
    expect(blocked).toHaveTextContent('1');
    expect(blocked).toHaveTextContent('1 por rótulo');
    expect(blocked).toHaveTextContent('não foram lidos nesta fonte');
    // Os itens do cenário têm histórico de status: cada um levou n dias em andamento, mediana 3 e percentil 85 em 6.
    expect(
      within(issues).getByRole('button', { name: 'Tempo de trabalho' }).closest('dt')!.nextElementSibling
    ).toHaveTextContent('3');
    expect(within(issues).getByRole('button', { name: 'Tempo de trabalho' }).closest('div')).toHaveTextContent(
      '85% em até 6'
    );
    // O pull request não traz histórico de status: o motivo aparece no lugar do número.
    const pulls = within(flow).getByRole('group', { name: 'Pull requests' });
    expect(within(pulls).getByText(/A fonte não informa quando o trabalho começou/)).toBeInTheDocument();
    expect(within(flow).getAllByText('A fonte não informa prazo para estes itens.')).toHaveLength(2);
    expect(
      within(flow).getByRole('table', { name: 'Issues: itens entregues e itens novos por semana' })
    ).toBeInTheDocument();
    expect(within(flow).queryByText('Dados incompletos')).not.toBeInTheDocument();
    expect(within(flow).getByText('Como os números de fluxo são contados')).toBeInTheDocument();

    await expectNoA11yViolations(container);
  });

  it('riscos: cada risco com a regra, a evidência e o que fazer', async () => {
    const { container } = await withSources();
    await openArea('Riscos');

    const risks = screen.getByRole('heading', { name: 'Riscos' }).closest('section')!;
    const list = within(risks).getByRole('list', { name: 'Riscos detectados' });
    const [first] = within(list).getAllByRole('listitem');
    expect(first).toHaveTextContent('Itens com prazo vencido');
    expect(first).toHaveTextContent('Gravidade alta');
    expect(first).toHaveTextContent('O que fazer:');
    expect(screen.getByRole('heading', { name: 'Histórico dos riscos' })).toBeInTheDocument();

    await expectNoA11yViolations(container);
  });

  it('decisões: o aviso de que não dá para editar vem antes dos campos, e o estado vazio sai do formulário aberto', async () => {
    await withSources();
    await openArea('Decisões');

    expect(await screen.findByText(/Nenhuma decisão registrada neste projeto/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Registrar uma decisão' }));

    const form = screen.getByRole('form', { name: 'Nova decisão' });
    const notice = within(form).getByText(/ela não pode ser editada nem apagada/);
    const title = within(form).getByRole('textbox', { name: 'Título' });
    expect(notice.compareDocumentPosition(title) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.queryByText(/Nenhuma decisão registrada neste projeto/)).not.toBeInTheDocument();
  });

  it('fontes: de onde vêm os dados, e o que ainda não é calculado fica recolhido', async () => {
    const { engine, container } = await withSources();
    await openArea('Fontes');

    const sources = screen.getByRole('heading', { name: 'Fontes de dados' }).closest('section')!;
    expect(within(sources).getByText('acme/app')).toBeInTheDocument();
    expect(within(sources).getByText(/GitHub · Issues: 1, Pull requests: 1 · lido/)).toBeInTheDocument();
    const missing = screen.getByText('O que ainda não é calculado').closest('details')!;
    expect(missing).not.toHaveAttribute('open');
    expect(within(missing).getByText('Mudança de escopo.')).toBeInTheDocument();
    expect(within(missing).queryByText('Bloqueios.')).not.toBeInTheDocument();
    expect(within(missing).queryByText('Cycle time.')).not.toBeInTheDocument();
    expect(within(missing).queryByText('Previsão de entrega.')).not.toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'run.linked')).toBe(true);

    await expectNoA11yViolations(container);
  });
});

describe('summarizeActivity', () => {
  it('soma as fontes na ordem do fluxo e guarda a leitura mais antiga', () => {
    const other = {
      ...syncedIntegration,
      id: 'pint-000000000002',
      items: {
        total: 4,
        byKind: { issues: 4 },
        byStatusCategory: { inProgress: 3, done: 1, revisao: 2 },
        lastSyncedAt: '2026-11-01T08:00:00+00:00'
      }
    };

    const summary = summarizeActivity([syncedIntegration, other]);

    expect(summary.total).toBe(8);
    expect(summary.byCategory).toEqual([
      { category: 'todo', label: 'A fazer', count: 1 },
      { category: 'inProgress', label: 'Em andamento', count: 3 },
      { category: 'done', label: 'Concluídas', count: 2 },
      { category: 'revisao', label: 'revisao', count: 2 }
    ]);
    expect(summary.oldestReadAt).toBe('2026-11-01T08:00:00+00:00');
  });

  it('sem fontes não há total nem data', () => {
    expect(summarizeActivity([])).toEqual({ total: 0, byCategory: [], oldestReadAt: null });
  });
});

describe('Gestão · marcos', () => {
  it('sem fonte vinculada a seção nem aparece', async () => {
    const engine = fakeIntegrationEngine();
    renderPage(engine.client, loja);

    await screen.findByRole('heading', { name: 'Nenhuma ferramenta vinculada' });

    expect(screen.queryByRole('heading', { name: 'Marcos' })).not.toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'management.milestones')).toBe(false);
  });

  it('com fonte mostra cada marco com o andamento, o prazo e a previsão do que falta', async () => {
    await withSources();
    await openArea('Entregas');

    const section = (await screen.findByRole('heading', { name: 'Marcos' })).closest('section')!;
    const list = await within(section).findByRole('list', { name: 'Marcos do projeto' });

    const v1 = within(list).getByText('v1.0').closest('li')!;
    expect(v1).toHaveTextContent('Issues · prazo 12/12/2026');
    expect(v1).toHaveTextContent('No prazo');
    expect(v1).toHaveTextContent('4 de 10 itens entregues, 6 abertos');
    expect(v1).toHaveTextContent(
      'Previsão do que falta: Otimista 03/12/2026 · Provável 03/12/2026 · Conservador 03/12/2026'
    );
    expect(within(list).getByText('v2.0').closest('li')).toHaveTextContent('Sem prazo');
    expect(section).toHaveTextContent('Sem marco: Issues: 21 (1 abertos).');
  });
});

describe('Gestão · execuções ligadas a itens', () => {
  it('sem fonte vinculada a seção nem aparece', async () => {
    const engine = fakeIntegrationEngine();
    renderPage(engine.client, loja);

    await screen.findByRole('heading', { name: 'Nenhuma ferramenta vinculada' });

    expect(screen.queryByText('Execuções ligadas a itens')).not.toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'run.linked')).toBe(false);
  });

  it('com fonte e sem ligação diz como ligar, apontando para Execuções', async () => {
    await withSources();
    await openArea('Fontes');

    const section = (await screen.findByRole('heading', { name: 'Execuções ligadas a itens' })).closest('section')!;

    expect(
      await within(section).findByText(/Nenhuma execução foi ligada a um item deste projeto ainda/)
    ).toBeInTheDocument();
    expect(within(section).getByRole('link', { name: 'Abrir Execuções' })).toHaveAttribute('href', '/execucoes');
  });

  it('mostra o item com título e situação e as execuções ligadas a ele', async () => {
    const engine = fakeIntegrationEngine();
    engine.seed(loja.projectId);
    engine.seedLinked(linkedFixture.items);
    renderPage(engine.client, loja);
    await screen.findByRole('heading', { name: 'O que pede atenção' });
    await openArea('Fontes');

    const section = (await screen.findByRole('heading', { name: 'Execuções ligadas a itens' })).closest('section')!;
    expect(within(section).getByRole('list', { name: 'Resumo das execuções ligadas' })).toBeInTheDocument();
    await userEvent.click(within(section).getByText('Ver cada item e execução'));

    const items = await within(section).findByRole('list', { name: 'Itens com execuções ligadas' });
    expect(items).toHaveTextContent('#41');
    expect(items).toHaveTextContent('Pagamento por Pix');
    expect(items).toHaveTextContent('GitHub');
    const runs = within(items).getByRole('list', { name: 'Execuções ligadas ao item 41' });
    expect(runs.children).toHaveLength(2);
    expect(runs.children[0]).toHaveTextContent('Pedido de engenharia · Falhou');
    expect(runs.children[1]).toHaveTextContent('Configuração aplicada · Concluído');
  });

  it('um item que saiu do recorte aparece sem título', async () => {
    const engine = fakeIntegrationEngine();
    engine.seed(loja.projectId);
    engine.seedLinked([
      { ...linkedFixture.items[0]!, available: false, title: null, status: null, statusCategory: null }
    ]);
    renderPage(engine.client, loja);
    await screen.findByRole('heading', { name: 'O que pede atenção' });
    await openArea('Fontes');

    const section = (await screen.findByRole('heading', { name: 'Execuções ligadas a itens' })).closest('section')!;
    await userEvent.click(within(section).getByText('Ver cada item e execução'));

    expect(await within(section).findByText('fora do recorte atual da integração')).toBeInTheDocument();
    expect(section).not.toHaveTextContent('Pagamento por Pix');
  });
});
