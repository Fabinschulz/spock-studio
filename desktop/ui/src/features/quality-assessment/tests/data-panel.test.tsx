import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import dataFixture from '@contracts/fixtures/golden/quality-assessment-data.json';
import dataPlanFixture from '@contracts/fixtures/golden/quality-assessment-data-plan.json';
import dataPlanRejectedFixture from '@contracts/fixtures/golden/quality-assessment-data-plan-rejected.json';
import dataSchemaFixture from '@contracts/fixtures/golden/quality-assessment-data-schema.json';
import dataTargetFixture from '@contracts/fixtures/golden/quality-assessment-data-target.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import planFixture from '@contracts/fixtures/golden/quality-assessment-plan.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { EngineError } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { TestDataView } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { AssessmentsPage } from '../assessments-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };
const ID = assessmentFixture.assessment.id;
const DATA_HASH = dataPlanFixture.plan.hash;

type Call = { method: string; params: Record<string, unknown> };

const empty = (): TestDataView => ({
  ...dataTargetFixture.data,
  target: null,
  engine: null,
  isolationStatement: null,
  plan: null,
  inventory: null
});

const marked = (): TestDataView => ({ ...dataTargetFixture.data });
const withPlan = (): TestDataView => ({ ...dataTargetFixture.data, plan: dataFixture.data.plan });
const afterRun = (): TestDataView => ({ ...dataFixture.data });
const stuck = (): TestDataView => ({
  ...dataFixture.data,
  cleanable: 1,
  inventory: {
    ...dataFixture.data.inventory,
    cleanupCode: 'DATA_FOREIGN_KEY_VIOLATION',
    remaining: 1,
    cleaned: 1,
    entries: dataFixture.data.inventory.entries.map((entry) =>
      entry.opId === 'c1' ? { ...entry, state: 'cleanup_failed', code: 'DATA_FOREIGN_KEY_VIOLATION' } : entry
    )
  }
});
const network = (view: TestDataView): TestDataView => ({
  ...view,
  engine: 'postgres',
  writeCredentialRequired: true,
  writeCredentials: { provided: false, expiresAt: null }
});
const shared = (view: TestDataView): TestDataView => ({
  ...view,
  target: view.target ? { ...view.target, isolation: 'shared' } : null,
  isolationStatement: 'Nada separa estes dados de teste dos demais: o banco é compartilhado.'
});

const connections = [
  { id: 'local', engine: 'sqlite', path: 'db/dev.sqlite' },
  { id: 'loja', engine: 'postgres', path: null },
  { id: 'legado', engine: 'mysql', path: null }
].map((item) => ({
  ...item,
  ssl: false,
  maxRows: null,
  declared: true,
  local: null,
  passwordStored: false,
  configured: true,
  savedHere: true,
  fileExists: item.engine === 'sqlite' ? true : null
}));

interface Fake {
  data: TestDataView;
  stored?: typeof planFixture.plan | null;
  /** O que o motor responde ao salvar o plano de dados. */
  submit?: unknown;
  cleanupLeaves?: boolean;
  runFails?: { code: string; message: string };
}

function clientFor({ data, stored = null, submit, cleanupLeaves = false, runFails }: Fake) {
  const calls: Call[] = [];
  const state = { data };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      switch (method) {
        case 'quality.assessment.list':
          return schema.parse({ assessments: listFixture.assessments });
        case 'quality.assessment.detail':
          return schema.parse({
            assessment: assessmentFixture.assessment,
            credentials: { provided: false, expiresAt: null }
          });
        case 'quality.assessment.plan.get':
          return schema.parse({ plan: stored });
        case 'quality.assessment.plan.proposal':
          return schema.parse({ proposal: null });
        case 'quality.assessment.data.get':
          return schema.parse({ data: state.data });
        case 'database.list':
          return schema.parse({
            overview: {
              projectId: project.projectId,
              stableId: 'spk-1',
              vaultAvailable: true,
              vaultName: 'cofre',
              vaultHint: null,
              databases: connections
            }
          });
        case 'quality.assessment.data.target.set':
          state.data = {
            ...dataTargetFixture.data,
            target: {
              ...dataTargetFixture.data.target,
              connectionId: String(params.connectionId),
              isolation: String(params.isolation)
            }
          };
          return schema.parse({ data: state.data });
        case 'quality.assessment.data.target.clear':
          state.data = empty();
          return schema.parse({ data: state.data });
        case 'quality.assessment.data.credentials.set':
          state.data = { ...state.data, writeCredentials: { provided: true, expiresAt: '2026-11-10T16:00:00+00:00' } };
          return schema.parse({ data: state.data });
        case 'quality.assessment.data.schema':
          return schema.parse(dataSchemaFixture);
        case 'quality.assessment.data.plan.set':
          if (submit) return schema.parse(submit);
          state.data = { ...state.data, plan: dataFixture.data.plan };
          return schema.parse({ accepted: true, plan: dataFixture.data.plan, problems: [] });
        case 'quality.assessment.data.cleanup':
          state.data = cleanupLeaves ? stuck() : { ...state.data, cleanable: 0 };
          return schema.parse({ data: state.data });
        case 'quality.assessment.run':
          if (runFails) throw new EngineError(runFails.code, runFails.message);
          return schema.parse({ runId: 'run-1' });
        case 'quality.assessment.execution':
          return schema.parse({ execution: null, paused: false });
        case 'run.snapshot':
          return schema.parse({
            runId: 'run-1',
            projectId: project.projectId,
            kind: 'assessment',
            state: 'completed',
            lastSeq: 0,
            events: [],
            result: null
          });
        default:
          throw new Error(method);
      }
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <AssessmentsPage client={client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );

const methods = (calls: Call[]) => calls.map((call) => call.method);

async function openTab(user: ReturnType<typeof userEvent.setup>, name: string) {
  await user.click(await screen.findByRole('tab', { name }));
  return screen.findByRole('tabpanel');
}

describe('Qualidade · Dados de teste', () => {
  it('sem banco marcado, só oferece SQLite e PostgreSQL e só marca depois de a pessoa dizer que o banco é de teste', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ data: empty() });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    const form = await within(panel).findByRole('form', { name: 'Marcar o banco de teste' });
    const mark = within(form).getByRole('button', { name: 'Marcar como banco de teste' });
    expect(mark).toBeDisabled();
    expect(within(panel).getByText(/só escreve dados de teste em SQLite e PostgreSQL/)).toBeVisible();

    await user.click(within(form).getByRole('combobox', { name: 'Conexão do banco de teste' }));
    expect(screen.queryByRole('option', { name: /legado/ })).not.toBeInTheDocument();
    await user.click(await screen.findByRole('option', { name: 'local (sqlite)' }));
    expect(mark).toBeDisabled();
    await user.click(within(form).getByRole('checkbox', { name: /Este banco é de teste/ }));
    await user.type(
      within(form).getByRole('textbox', { name: /Nome do banco, schema ou tenant/ }),
      '  banco so de teste '
    );
    await user.click(mark);

    expect(await within(panel).findByText('Banco marcado como de teste.')).toBeVisible();
    expect(calls.find((call) => call.method === 'quality.assessment.data.target.set')?.params).toEqual({
      projectId: project.projectId,
      assessmentId: ID,
      connectionId: 'local',
      markedAsTest: true,
      isolation: 'database',
      note: 'banco so de teste'
    });
    expect(within(panel).getByText(/Os dados de teste ficam num banco só de teste/)).toBeVisible();
  });

  it('com banco, plano e inventário, mostra o plano em frases e o inventário só com tabela e chave', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ data: afterRun() });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    const plan = await within(panel).findByRole('region', { name: 'Plano de dados' });
    expect(
      within(plan).getByText(/Inserir em customers: name = "Cliente sintetico", email = "sintetica.teste@exemplo.test"/)
    ).toBeVisible();
    expect(within(plan).getByText(/Inserir em orders: total = "49.90", customer_id = o valor de c1.id/)).toBeVisible();

    const inventory = screen.getByRole('region', { name: 'Inventário' });
    expect(within(inventory).getByText('2 linhas criadas')).toBeVisible();
    expect(within(inventory).getByText('2 apagadas')).toBeVisible();
    expect(within(inventory).getByText('Nada ficou no banco')).toBeVisible();
    expect(within(inventory).getByText('id=2')).toBeVisible();
    expect(within(inventory).queryByText(/sintetica.teste@exemplo.test/)).not.toBeInTheDocument();
    expect(within(inventory).queryByRole('button', { name: /Apagar as linhas/ })).not.toBeInTheDocument();
    await expectNoA11yViolations(document.body);
  });

  it('lê as tabelas do banco e avisa que a coluna de nome sensível não recebe valor', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ data: marked() });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    await user.click(await within(panel).findByRole('button', { name: 'Ler as tabelas do banco de teste' }));

    const table = await within(panel).findByRole('table', { name: 'Tabelas do banco de teste' });
    expect(within(table).getByText('customers')).toBeVisible();
    expect(within(table).getByText(/password_hash/)).toBeVisible();
    expect(within(table).getAllByText(/sem valor no plano \(nome sensível\)/)).toHaveLength(1);
    expect(within(table).getByText('Sem chave primária: o Spock não escreve nesta tabela')).toBeVisible();
  });

  it('um plano de dados que o motor recusa volta com todos os problemas e não é dado como salvo', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ data: marked(), submit: dataPlanRejectedFixture });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    await user.click(await within(panel).findByRole('button', { name: 'Salvar plano de dados' }));

    const alert = await within(panel).findByRole('alert');
    expect(within(alert).getByText('1 problema no plano:')).toBeVisible();
    expect(within(alert).getByText('operations[0]')).toBeVisible();
    expect(within(panel).queryByText(/Plano de dados salvo/)).not.toBeInTheDocument();
  });

  it('um texto que não é JSON não chega ao motor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ data: marked() });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    const editor = await within(panel).findByRole('textbox', { name: 'Plano de dados (JSON)' });
    await user.clear(editor);
    await user.type(editor, 'nao e json');
    await user.click(within(panel).getByRole('button', { name: 'Salvar plano de dados' }));

    expect(await within(panel).findByText(/O texto não é um JSON válido/)).toBeVisible();
    expect(methods(calls)).not.toContain('quality.assessment.data.plan.set');
  });

  it('um banco de rede pede a credencial de escrita, que vai só para o motor e não volta para a tela', async () => {
    const user = userEvent.setup();
    const secret = 'Qw7-senha-de-escrita-do-teste';
    const { client, calls } = clientFor({ data: network(marked()) });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    const card = await within(panel).findByRole('region', { name: 'Credencial de escrita' });
    expect(within(card).getByText('Não informada')).toBeVisible();
    await user.type(within(card).getByLabelText('Usuário de escrita'), 'svc_escrita');
    await user.type(within(card).getByLabelText('Senha de escrita'), secret);
    await user.click(within(card).getByRole('button', { name: 'Guardar credencial' }));

    expect(await within(card).findByText(/Informada até/)).toBeVisible();
    expect(within(card).getByLabelText('Senha de escrita')).toHaveValue('');
    expect(within(card).getByLabelText('Usuário de escrita')).toHaveValue('');
    expect(document.body.textContent).not.toContain(secret);
    expect(calls.find((call) => call.method === 'quality.assessment.data.credentials.set')?.params).toMatchObject({
      username: 'svc_escrita',
      password: secret
    });
  });

  it('um banco de arquivo não tem cartão de credencial de escrita', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ data: marked() });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    await within(panel).findByRole('region', { name: 'Plano de dados' });

    expect(within(panel).queryByRole('region', { name: 'Credencial de escrita' })).not.toBeInTheDocument();
  });

  it('linhas que a limpeza não apagou ficam no inventário, impedem desmarcar o banco e a pessoa apaga pela tela', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ data: stuck() });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    const inventory = await within(panel).findByRole('region', { name: 'Inventário' });
    expect(within(inventory).getByText('1 ainda no banco')).toBeVisible();
    expect(within(inventory).getByText(/A limpeza não terminou: uma linha aponta para outra/)).toBeVisible();
    expect(within(inventory).getByText('Criada, não apagada')).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Desmarcar' })).toBeDisabled();

    await user.click(within(inventory).getByRole('button', { name: 'Apagar as linhas do inventário' }));

    expect(await within(panel).findByText('Linhas apagadas do banco de teste.')).toBeVisible();
    expect(methods(calls)).toContain('quality.assessment.data.cleanup');
    expect(await within(panel).findByText('Nada ficou no banco')).toBeVisible();
  });

  it('a limpeza que ainda deixa linha diz quantas continuam', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ data: { ...stuck(), cleanable: 1 }, cleanupLeaves: true });
    renderPage(client);

    const panel = await openTab(user, 'Dados de teste');
    await user.click(await within(panel).findByRole('button', { name: 'Apagar as linhas do inventário' }));

    expect(await within(panel).findByText('1 linha continua no banco de teste.')).toBeVisible();
  });
});

describe('Qualidade · Aprovar o plano de dados junto do plano de testes', () => {
  async function openApproval(user: ReturnType<typeof userEvent.setup>) {
    await user.click(await screen.findByRole('tab', { name: 'Plano' }));
    return screen.findByRole('region', { name: 'Aprovar e executar' });
  }

  it('sem plano de dados a execução sai como sempre, sem o pedido de aprovação de dados', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ data: marked(), stored: planFixture.plan });
    renderPage(client);

    const approval = await openApproval(user);
    await user.click(await within(approval).findByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    expect(within(approval).queryByRole('checkbox', { name: /plano de dados/ })).not.toBeInTheDocument();
    await screen.findByRole('tab', { name: 'Execução' });
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).toEqual({
      projectId: project.projectId,
      assessmentId: ID,
      planHash: planFixture.plan.hash,
      confirmedScenarios: [],
      liveView: true
    });
  });

  it('com plano de dados, só executa depois de aprovar também a impressão do plano de dados, e a envia ao motor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ data: withPlan(), stored: planFixture.plan });
    renderPage(client);

    const approval = await openApproval(user);
    const run = within(approval).getByRole('button', { name: 'Executar o plano aprovado' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    expect(run).toBeDisabled();
    expect(within(approval).getByText(/Os dados de teste ficam num banco só de teste/)).toBeVisible();

    await user.click(
      await within(approval).findByRole('checkbox', { name: /aprovo que o Spock escreva no banco de teste/ })
    );
    expect(run).toBeEnabled();
    await user.click(run);

    await screen.findByRole('tab', { name: 'Execução' });
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).toEqual({
      projectId: project.projectId,
      assessmentId: ID,
      planHash: planFixture.plan.hash,
      confirmedScenarios: [],
      liveView: true,
      dataPlanHash: DATA_HASH,
      acceptSharedData: false
    });
  });

  it('com a separação compartilhada, exige também a ciência de que nada separa os dados de teste dos demais', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ data: shared(withPlan()), stored: planFixture.plan });
    renderPage(client);

    const approval = await openApproval(user);
    const run = within(approval).getByRole('button', { name: 'Executar o plano aprovado' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(
      await within(approval).findByRole('checkbox', { name: /aprovo que o Spock escreva no banco de teste/ })
    );
    expect(run).toBeDisabled();

    await user.click(within(approval).getByRole('checkbox', { name: /Sei que nada separa os dados de teste/ }));
    await user.click(run);

    await screen.findByRole('tab', { name: 'Execução' });
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).toMatchObject({
      dataPlanHash: DATA_HASH,
      acceptSharedData: true
    });
  });

  it('num banco de rede sem a credencial de escrita, avisa antes de o motor recusar', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ data: network(withPlan()), stored: planFixture.plan });
    renderPage(client);

    const approval = await openApproval(user);

    expect(await within(approval).findByText(/a credencial de escrita não foi informada/)).toBeVisible();
  });

  it('se o motor recusa a execução por causa dos dados, mostra o motivo e relê os dados de teste', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({
      data: withPlan(),
      stored: planFixture.plan,
      runFails: {
        code: 'DATA_CLEANUP_PENDING',
        message: 'Há linhas de uma execução anterior que ainda não foram apagadas.'
      }
    });
    renderPage(client);

    const approval = await openApproval(user);
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(
      await within(approval).findByRole('checkbox', { name: /aprovo que o Spock escreva no banco de teste/ })
    );
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    expect(await within(approval).findByText(/Há linhas de uma execução anterior/)).toBeVisible();
    expect(calls.filter((call) => call.method === 'quality.assessment.data.get').length).toBeGreaterThan(1);
  });
});
