import observationFixture from '@contracts/fixtures/engineering/modernization-parity-observation.json';
import pairsFixture from '@contracts/fixtures/engineering/modernization-pairs.json';
import scenariosFixture from '@contracts/fixtures/engineering/modernization-parity-scenarios.json';
import dataFixture from '@contracts/fixtures/golden/quality-assessment-data.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ParityObservationPanel } from '../../../components/parity/parity-observation';
import { callsOf, queuedClient } from '../../support/queued-engine';

const pair = pairsFixture.pairs[0]!;
const LEGACY = pair.legacy.projectId;
const MODERN = pair.modern.projectId;
const HASH = scenariosFixture.scenarios.hash;
const DATA_HASH = dataFixture.data.plan.hash;
const none = { scenarios: null, observation: null, current: null };
const noDataPlan = { data: { ...dataFixture.data, plan: null } };

const assessment = (id: string) => ({ assessments: [{ ...listFixture.assessments[0]!, id }] });

/** Cada projeto tem a própria avaliação aberta; o plano de dados existe só nos lados pedidos. */
const ready = (extra: Record<string, unknown[]> = {}, dataPlanOn: string[] = []) =>
  queuedClient({
    'modernization.parity.scenarios': [scenariosFixture],
    'modernization.parity.observation': [none],
    'quality.assessment.list': [
      ({ projectId }: { projectId: string }) =>
        assessment(projectId === LEGACY ? 'asm-000000000001' : 'asm-000000000002')
    ],
    'quality.assessment.data.get': [
      ({ projectId }: { projectId: string }) => (dataPlanOn.includes(projectId) ? dataFixture : noDataPlan)
    ],
    ...extra
  });

function renderPanel(client: EngineClient) {
  const onObserved = vi.fn();
  const view = render(
    <AppProviders>
      <ParityObservationPanel client={client} pair={pair} onObserved={onObserved} />
    </AppProviders>
  );
  return { ...view, onObserved };
}

async function choose(user: ReturnType<typeof userEvent.setup>, field: string) {
  await user.click(await screen.findByRole('combobox', { name: field }));
  await user.click(within(await screen.findByRole('listbox')).getByRole('option'));
}

async function chooseBoth(user: ReturnType<typeof userEvent.setup>) {
  await choose(user, 'Avaliação do sistema do legado');
  await choose(user, 'Avaliação do sistema do moderno');
}

const run = () => screen.getByRole('button', { name: 'Executar nos dois lados' });
const approve = () => screen.getByRole('checkbox', { name: /Li os 4 cenários e aprovo a execução nos dois lados/ });

async function confirm(user: ReturnType<typeof userEvent.setup>) {
  await user.click(run());
  const dialog = within(screen.getByRole('group', { name: 'Executar os cenários nos dois lados' }));
  await user.click(dialog.getByRole('button', { name: 'Executar nos dois lados' }));
}

describe('Paridade · comportamento observado · os cenários', () => {
  it('sem arquivo e sem execução, diz que nada foi observado e não oferece executar', async () => {
    const { client, request } = queuedClient({
      'modernization.parity.scenarios': [{ scenarios: null }],
      'modernization.parity.observation': [none]
    });
    renderPanel(client);

    expect(await screen.findByText('O projeto moderno ainda não tem cenários de comportamento')).toBeVisible();
    expect(screen.getByText(/isso não diz nada sobre o comportamento/)).toBeVisible();
    expect(await screen.findByText(/Nenhuma execução foi pedida para este par ainda/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Executar nos dois lados' })).not.toBeInTheDocument();
    expect(callsOf(request, 'quality.assessment.list')).toHaveLength(0);
  });

  it('o arquivo recusado mostra os problemas com o campo, e nada pode ser executado', async () => {
    const refused = {
      scenarios: {
        ...scenariosFixture.scenarios,
        contract: null,
        valid: false,
        hash: null,
        capabilities: 'not_checked',
        scenarios: [],
        problems: [
          {
            code: 'PARITY_SCENARIO_SIDE_STEPS',
            where: 'scenarios[0].sideSteps.legacy[1]',
            message: 'O caminho de um lado só leva passos de ação: a expectativa fica nos passos comuns.'
          }
        ]
      }
    };
    const { client } = ready({ 'modernization.parity.scenarios': [refused] });
    renderPanel(client);

    expect(await screen.findByText(/não passam na conferência: 1 problema/)).toBeVisible();
    const problems = within(screen.getByRole('list', { name: 'Problemas dos cenários' }));
    expect(problems.getByText('scenarios[0].sideSteps.legacy[1]')).toBeVisible();
    expect(problems.getByText(/a expectativa fica nos passos comuns/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Executar nos dois lados' })).not.toBeInTheDocument();
    expect(screen.queryByText(/não foram conferidos/)).not.toBeInTheDocument();
  });

  it('cada cenário mostra o par de funcionalidades, o caminho de cada lado e os passos comuns', async () => {
    const user = userEvent.setup();
    const { client } = ready();
    renderPanel(client);

    const list = within(await screen.findByRole('list', { name: 'Cenários gravados' }));
    const row = within(list.getByText('Abrir a tela de entrada').closest('li')!);
    expect(row.getByText('/entrar no legado e /entrar no moderno')).toBeVisible();
    expect(row.getByText('Caminho próprio por lado')).toBeVisible();

    await user.click(row.getByText('Abrir a tela de entrada'));
    const legacy = within(row.getByRole('list', { name: 'Caminho só do legado' }));
    expect(legacy.getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'Abrir /inicio',
      expect.stringMatching(/^Clicar em /)
    ]);
    expect(
      within(row.getByRole('list', { name: 'Caminho só do moderno' }))
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual(['Abrir /entrar']);
    expect(
      within(row.getByRole('list', { name: 'Passos comuns aos dois lados' })).getAllByRole('listitem')
    ).toHaveLength(1);
    expect(row.getByText(/é isso que faz dos dois o mesmo cenário/)).toBeVisible();
  });

  it('o aviso do par vem com a palavra da tela, e a funcionalidade desconhecida aparece pelo id', async () => {
    const user = userEvent.setup();
    const { client } = ready();
    renderPanel(client);

    const list = within(await screen.findByRole('list', { name: 'Cenários gravados' }));
    const unknown = within(list.getByText('Abrir uma tela que a leitura não tem').closest('li')!);
    expect(unknown.getByText(/capability:entry_point:lib\/antiga.dart#ep:page \/antiga no legado/)).toBeVisible();
    expect(unknown.getByText('Pode não contar')).toBeVisible();

    await user.click(unknown.getByText('Abrir uma tela que a leitura não tem'));
    expect(unknown.getByText(/A funcionalidade do legado não existe na leitura atual da paridade/)).toBeVisible();

    const written = within(list.getByText('Cadastrar um cliente').closest('li')!);
    expect(written.getByText('Escreve na aplicação')).toBeVisible();
  });

  it('diz quando os pares não puderam ser conferidos contra a paridade', async () => {
    const unchecked = { scenarios: { ...scenariosFixture.scenarios, capabilities: 'not_checked' } };
    const { client } = ready({ 'modernization.parity.scenarios': [unchecked] });
    renderPanel(client);

    expect(await screen.findByText(/Os pares de funcionalidades não foram conferidos/)).toBeVisible();
  });
});

describe('Paridade · comportamento observado · o pedido', () => {
  it('só executa com as duas avaliações escolhidas, os cenários aprovados e a confirmação', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({
      'modernization.parity.observation': [none, observationFixture],
      'modernization.parity.observe': [observationFixture]
    });
    renderPanel(client);

    const missing = within(await screen.findByRole('list', { name: 'O que falta para executar' }));
    expect(missing.getByText('Escolha a avaliação do sistema do legado.')).toBeVisible();
    expect(missing.getByText('Escolha a avaliação do sistema do moderno.')).toBeVisible();
    expect(missing.getByText('Marque que leu e aprova os cenários.')).toBeVisible();
    expect(run()).toBeDisabled();

    await chooseBoth(user);
    await user.click(approve());
    expect(screen.queryByRole('list', { name: 'O que falta para executar' })).not.toBeInTheDocument();

    await user.click(run());
    const dialog = within(screen.getByRole('group', { name: 'Executar os cenários nos dois lados' }));
    expect(dialog.getByText(/viram o plano de testes da avaliação escolhida em cada lado/)).toBeVisible();
    expect(dialog.getByText(/1 cenário com escrita não foi confirmado e não roda/)).toBeVisible();
    expect(callsOf(request, 'modernization.parity.observe')).toHaveLength(0);

    await user.click(dialog.getByRole('button', { name: 'Executar nos dois lados' }));
    expect(await screen.findByText(/Execução pedida nos dois lados/)).toBeVisible();
    expect(callsOf(request, 'modernization.parity.observe')[0]![1]).toEqual({
      pairId: pair.id,
      scenariosHash: HASH,
      legacyAssessmentId: 'asm-000000000001',
      modernAssessmentId: 'asm-000000000002',
      confirmedScenarios: []
    });
    expect(await screen.findByRole('table', { name: 'Desfecho de cada cenário nos dois lados' })).toBeVisible();
  });

  it('o cenário que escreve só vai no pedido quando a pessoa o marca', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({ 'modernization.parity.observe': [observationFixture] });
    renderPanel(client);

    await chooseBoth(user);
    await user.click(screen.getByRole('checkbox', { name: 'Cadastrar um cliente: POST /api/clientes' }));
    await user.click(approve());
    await confirm(user);

    expect(await screen.findByText(/Execução pedida nos dois lados/)).toBeVisible();
    expect(callsOf(request, 'modernization.parity.observe')[0]![1]).toMatchObject({
      confirmedScenarios: ['cliente-novo']
    });
  });

  it('o plano de dados de um lado pede a aprovação daquele lado e vai no pedido só dele', async () => {
    const user = userEvent.setup();
    const { client, request } = ready({ 'modernization.parity.observe': [observationFixture] }, [MODERN]);
    renderPanel(client);

    await chooseBoth(user);
    await user.click(approve());
    expect(
      within(await screen.findByRole('list', { name: 'O que falta para executar' })).getByText(
        'Aprove o plano de dados de teste do moderno.'
      )
    ).toBeVisible();
    expect(run()).toBeDisabled();
    expect(screen.getAllByRole('group', { name: 'Dados de teste no banco' })).toHaveLength(1);

    await user.click(screen.getByRole('checkbox', { name: /Li o plano de dados e aprovo/ }));
    await confirm(user);

    expect(await screen.findByText(/Execução pedida nos dois lados/)).toBeVisible();
    const sent = callsOf(request, 'modernization.parity.observe')[0]![1];
    expect(sent).toMatchObject({ modernDataPlanHash: DATA_HASH, modernAcceptSharedData: false });
    expect(sent).not.toHaveProperty('legacyDataPlanHash');
  });

  it('quando o moderno não começa, mostra o que o motor disse e nada aparece como observado', async () => {
    const user = userEvent.setup();
    const { client } = ready({
      'modernization.parity.observe': [
        new EngineError(
          'PARITY_OBSERVATION_SECOND_SIDE_NOT_STARTED',
          'A execução no moderno não começou: Já existe uma execução em andamento neste projeto. A do legado foi interrompida e nada foi observado. Mande executar de novo.'
        )
      ]
    });
    renderPanel(client);

    await chooseBoth(user);
    await user.click(approve());
    await confirm(user);

    expect(await screen.findByText(/A do legado foi interrompida e nada foi observado/)).toBeVisible();
    expect(screen.getByText(/Nenhuma execução foi pedida para este par ainda/)).toBeVisible();
    expect(screen.queryByText(/Execução pedida nos dois lados/)).not.toBeInTheDocument();
  });

  it('com uma observação em andamento não deixa pedir outra', async () => {
    const user = userEvent.setup();
    const running = { ...observationFixture, observation: { ...observationFixture.observation, state: 'running' } };
    const { client } = ready({ 'modernization.parity.observation': [running] });
    renderPanel(client);

    await chooseBoth(user);
    await user.click(approve());

    expect(
      within(screen.getByRole('list', { name: 'O que falta para executar' })).getByText(
        /Há uma observação em andamento/
      )
    ).toBeVisible();
    expect(run()).toBeDisabled();
  });

  it('o projeto sem avaliação pronta diz o que fazer, e as que ficaram de fora são contadas', async () => {
    const closed = { ...listFixture.assessments[0]!, id: 'asm-00000000000c', state: 'cancelled' };
    const { client } = ready({
      'quality.assessment.list': [
        ({ projectId }: { projectId: string }) =>
          projectId === LEGACY
            ? { assessments: [closed] }
            : { assessments: [{ ...listFixture.assessments[0]!, id: 'asm-000000000002' }, closed] }
      ]
    });
    renderPanel(client);

    expect(
      await screen.findByText(/Loja Legada não tem avaliação do sistema aberta com o ambiente conferido/)
    ).toBeVisible();
    expect(screen.getByText(/1 avaliação ficou de fora/)).toBeVisible();
    expect(screen.queryByRole('combobox', { name: 'Avaliação do sistema do legado' })).not.toBeInTheDocument();
  });
});

describe('Paridade · comportamento observado · o resultado', () => {
  it('mostra o que cada cenário deu em cada lado, o desfecho, o total em contagem e os pontos cegos', async () => {
    const { client } = ready({ 'modernization.parity.observation': [observationFixture] });
    const { container } = renderPanel(client);

    const table = within(await screen.findByRole('table', { name: 'Desfecho de cada cenário nos dois lados' }));
    const agree = within(table.getByRole('row', { name: /Cenário entrar/ }));
    expect(agree.getAllByText('Passou')).toHaveLength(2);
    expect(agree.getByText('Concorda')).toBeVisible();
    const diverge = within(table.getByRole('row', { name: /Cenário painel/ }));
    expect(diverge.getByText('Falhou')).toBeVisible();
    expect(diverge.getByText('Diverge')).toBeVisible();

    expect(screen.getByText(/1 cenário concorda, 1 diverge, 0 sem dado/)).toBeVisible();
    expect(screen.getByText('Execução terminada')).toBeVisible();
    expect(screen.getAllByText(/sem plano de dados de teste/)).toHaveLength(2);
    const blind = within(screen.getByRole('list', { name: 'O que esta observação não vê' }));
    expect(blind.getByText(/não diz que o resto da funcionalidade se comporta igual/)).toBeVisible();
    expect(blind.getAllByRole('listitem')).toHaveLength(observationFixture.observation.blindSpots.length);
    expect(container.textContent).not.toMatch(/%/);
    await expectNoA11yViolations(container);
  });

  it('em andamento, diz o intervalo sem registro, não soma total e não dá desfecho ao que ainda roda', async () => {
    const running = {
      ...observationFixture,
      observation: {
        ...observationFixture.observation,
        state: 'running',
        scenarios: observationFixture.observation.scenarios.map((scenario) => ({
          ...scenario,
          modern: { state: 'running', code: null },
          outcome: 'no_data',
          reason: 'modern_not_observed'
        })),
        totals: { agree: 0, diverge: 0, noData: 2 }
      }
    };
    const { client } = ready({ 'modernization.parity.observation': [running] });
    renderPanel(client);

    expect(await screen.findByText('Executando nos dois lados')).toBeVisible();
    expect(screen.getByText(/o primeiro registro da execução só é gravado quando ela começa a rodar/)).toBeVisible();
    const table = within(screen.getByRole('table', { name: 'Desfecho de cada cenário nos dois lados' }));
    expect(table.getAllByText('Executando')).toHaveLength(2);
    expect(table.getAllByText('Aguardando as duas execuções')).toHaveLength(2);
    expect(screen.queryByText(/sem dado\./)).not.toBeInTheDocument();
  });

  it('Sem dado vem com o motivo, e a observação de cenários antigos é avisada', async () => {
    const stale = {
      ...observationFixture,
      current: false,
      observation: {
        ...observationFixture.observation,
        scenarios: observationFixture.observation.scenarios.map((scenario) => ({
          ...scenario,
          legacy: { state: 'failed', code: null },
          modern: { state: 'missing', code: 'execution_missing' },
          outcome: 'no_data',
          reason: 'modern_not_observed'
        })),
        totals: { agree: 0, diverge: 0, noData: 2 }
      }
    };
    const { client } = ready({ 'modernization.parity.observation': [stale] });
    renderPanel(client);

    expect(await screen.findByText(/Os cenários gravados mudaram depois desta observação/)).toBeVisible();
    const table = within(screen.getByRole('table', { name: 'Desfecho de cada cenário nos dois lados' }));
    expect(table.getAllByText('Sem execução')).toHaveLength(2);
    expect(table.getAllByText('Sem dado')).toHaveLength(2);
    expect(table.getAllByText('Não rodou até o fim no moderno.')).toHaveLength(2);
    expect(screen.getByText(/0 cenários concordam, 0 divergem, 2 sem dado/)).toBeVisible();
  });

  it('o lado com plano de dados aprovado diz a impressão que foi aprovada', async () => {
    const withData = {
      ...observationFixture,
      observation: {
        ...observationFixture.observation,
        modern: { ...observationFixture.observation.modern, dataPlanHash: DATA_HASH }
      }
    };
    const { client } = ready({ 'modernization.parity.observation': [withData] });
    renderPanel(client);

    expect(await screen.findByText(DATA_HASH.slice(0, 12))).toBeVisible();
    expect(screen.getAllByText(/sem plano de dados de teste/)).toHaveLength(1);
  });

  it('a tela de pedir, com dados de teste por aprovar, não tem violação de acessibilidade', async () => {
    const user = userEvent.setup();
    const { client } = ready({}, [LEGACY, MODERN]);
    const { container } = renderPanel(client);

    await chooseBoth(user);
    expect(await screen.findAllByRole('group', { name: 'Dados de teste no banco' })).toHaveLength(2);
    await expectNoA11yViolations(container);
  });
});
