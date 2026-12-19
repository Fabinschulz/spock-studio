import listFixture from '@contracts/fixtures/golden/quality-list.json';
import reviewFixture from '@contracts/fixtures/golden/quality-review.json';
import tracesFixture from '@contracts/fixtures/timeline/traces.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { QualityPage } from '../quality-page';
import { ProjectSelectionProvider } from '@/features/project-selection';

const loja = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

type Options = {
  fail?: { code: string; message: string };
  replies?: Record<string, unknown>;
  modelAvailable?: boolean;
};

const gate = {
  id: 'test:.:npm',
  kind: 'test',
  tool: 'npm',
  command: 'npm run test',
  directory: '.',
  origin: 'script "test" do package.json'
};

function fakeEngine(options: Options = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      if (method === 'quality.review.start' && options.fail)
        throw new EngineError(options.fail.code, options.fail.message);
      const reply: Record<string, unknown> = {
        'quality.review.start': reviewFixture,
        'quality.review.detail': reviewFixture,
        'quality.review.list': listFixture,
        'quality.gates.list': { gates: [gate], modelAvailable: options.modelAvailable ?? true },
        'quality.checks.list': {
          checks: [{ ...gate, authorization: 'none', authorizedAt: null, lastRun: null }],
          runLimit: 3
        },
        'timeline.traces': tracesFixture,
        ...options.replies
      };
      return schema.parse(reply[method]);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

function renderPage(client: EngineClient, project: typeof loja | null = loja) {
  return render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <QualityPage client={client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

describe('Revisão de código', () => {
  it('pede um projeto antes de qualquer coisa', () => {
    renderPage(fakeEngine().client, null);

    expect(screen.getByRole('heading', { name: 'Revisão de código' })).toBeInTheDocument();
    expect(screen.getByText('Qualidade')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Revisar alterações locais' })).not.toBeInTheDocument();
  });

  it('revisa as alterações locais e separa confirmados, a conferir e recomendações, sem mostrar segredo', async () => {
    const engine = fakeEngine();
    const { container } = renderPage(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    const confirmed = await screen.findByRole('region', { name: 'Problemas confirmados' });
    const toCheck = screen.getByRole('region', { name: 'A conferir' });
    expect(within(confirmed).getByText('Credencial de um provedor no código alterado')).toBeInTheDocument();
    expect(within(toCheck).getByText('Erro engolido por um tratamento vazio')).toBeInTheDocument();
    expect(screen.getAllByText('Reprovada').length).toBeGreaterThanOrEqual(1);
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'working_tree'
    });
    expect(container).not.toHaveTextContent(/ghp_/);
    await expectNoA11yViolations(container);
  });

  it('diz quem avaliou e o que não foi verificado: nenhum juiz de IA rodou', async () => {
    renderPage(fakeEngine().client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    const judges = await screen.findByRole('region', { name: 'Quem avaliou' });
    expect(within(judges).getByText('Revisão por modelo de IA')).toBeInTheDocument();
    expect(within(judges).getAllByText('Não executada').length).toBeGreaterThanOrEqual(3);
    const limits = screen.getByRole('region', { name: 'O que não foi verificado' });
    expect(limits).toHaveTextContent('build, testes e lint não rodaram');
  });

  describe('conformidade com o Harness, junto dos juízes', () => {
    const conformanceFinding = {
      ruleId: 'QR-REL-001',
      ruleQuote: 'tratada, registrada ou repassada',
      path: 'src/pagamento.js',
      line: 2,
      excerpt: 'fetch(url).catch(() => {});',
      title: 'Falha descartada',
      explanation: 'O catch vazio descarta o erro do fetch.'
    };
    const run = (state: 'used' | 'failed' | 'skipped', failureCode: string | null = null) => ({
      purpose: 'conformance',
      state,
      model: state === 'skipped' ? null : 'modelo',
      modelVersion: null,
      promptHash: null,
      inputTokens: 10,
      outputTokens: 5,
      accepted: 0,
      discarded: 0,
      failureCode
    });
    const reply = (conformanceLine: unknown, conformance: unknown = null) => ({
      ...reviewFixture,
      review: { ...reviewFixture.review, conformance },
      conformanceLine
    });
    const open = async (replyWith: unknown) => {
      renderPage(fakeEngine({ replies: { 'quality.review.start': replyWith } }).client);
      await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
      return within(await screen.findByRole('region', { name: 'Quem avaliou' }));
    };
    const notice =
      'A conformidade mede a aderência da alteração às regras e skills do Harness gravadas neste projeto. Nunca bloqueia o veredito.';

    it('o harness do projeto aparece como não medido e nunca como seguido', async () => {
      const judges = await open({
        ...reviewFixture,
        harnessFollow: {
          state: 'not_measured',
          headline: 'Harness do projeto: seguimento não medido.',
          details: ['O Spock não rodou 1 gate do projeto (scripts/check_commit.py): não sabe se passaram.'],
          notice: 'Passar pelos juízes do Spock não quer dizer que o harness do projeto foi seguido.'
        }
      });

      const row = judges.getByLabelText('Harness do projeto');
      expect(within(row).getByText('Não medido')).toBeInTheDocument();
      expect(row).toHaveTextContent(/não rodou 1 gate do projeto/);
      expect(row).toHaveTextContent(/não quer dizer que o harness do projeto foi seguido/);
      expect(within(row).queryByText('Seguido')).not.toBeInTheDocument();
    });

    it('apagar parte do harness aparece como não seguido, em tom de perigo', async () => {
      const judges = await open({
        ...reviewFixture,
        harnessFollow: {
          state: 'not_followed',
          headline: 'Harness do projeto: não seguido, a entrega apagou parte dele.',
          details: ['O diff apagou ou renomeou 1 peça do harness: scripts/check_commit.py.'],
          notice: 'Passar pelos juízes do Spock não quer dizer que o harness do projeto foi seguido.'
        }
      });

      expect(within(judges.getByLabelText('Harness do projeto')).getByText('Não seguido')).toBeInTheDocument();
    });

    it('o lint do harness que passou aparece com o que foi medido e sem dizer que o harness foi seguido', async () => {
      const judges = await open({
        ...reviewFixture,
        harnessFollow: {
          state: 'gates_passed',
          headline: 'Harness do projeto: o gate de lint do harness passou. O resto não foi medido.',
          details: [
            'O gate do harness `python scripts/harness_lint.py` rodou com a sua autorização e passou (Terminou sem erro em 0,8 s).',
            'O Spock não rodou 1 gate do projeto (scripts/check_commit.py): não sabe se passaram.'
          ],
          notice: 'Passar pelos juízes do Spock não quer dizer que o harness do projeto foi seguido.'
        }
      });

      const row = judges.getByLabelText('Harness do projeto');
      expect(within(row).getByText('Gates do harness passaram')).toBeInTheDocument();
      expect(row).toHaveTextContent(/rodou com a sua autorização e passou/);
      expect(row).toHaveTextContent(/O resto não foi medido/);
      expect(row).toHaveTextContent(/não rodou 1 gate do projeto/);
      expect(within(row).queryByText('Seguido')).not.toBeInTheDocument();
    });

    it('sem a conferência pedida diz que não foi verificada, em vez de calar', async () => {
      const judges = await open(reviewFixture);

      const row = judges.getByLabelText('Conformidade com o Harness');
      expect(row).toHaveTextContent('Não verificada');
      expect(row).toHaveTextContent('Conformidade com o Harness: não verificada.');
      expect(row).toHaveTextContent(/não foi pedida nesta revisão/);
      expect(row).toHaveTextContent(/Não mede a qualidade das regras/);
      expect(row).toHaveTextContent(/nunca bloqueia o veredito/);
    });

    it('rodou com achado: pede conferência, conta aceitos e descartados e não soa como aprovação', async () => {
      const judges = await open(
        reply(
          {
            state: 'ran',
            headline: 'Conformidade com o Harness: rodou e o modelo apontou 1 possível quebra de regra, a conferir.',
            details: [
              '1 regra ou skill usada na conferência.',
              '1 achado aceito e 3 descartados por não citarem a regra ou uma linha adicionada do diff.'
            ],
            notice
          },
          {
            run: run('used'),
            findings: [conformanceFinding],
            rulesSent: ['QR-REL-001'],
            rulesNotApplicable: 0,
            omissions: []
          }
        )
      );

      const row = judges.getByLabelText('Conformidade com o Harness');
      expect(within(row).getByText('Rodou, a conferir')).toBeInTheDocument();
      expect(row).toHaveTextContent('1 achado aceito e 3 descartados');
      expect(row).toHaveTextContent('Nunca bloqueia o veredito');
      expect(row).not.toHaveTextContent(/conforme|aprovad/i);
    });

    it('rodou sem achado não é verde nem diz conforme', async () => {
      const judges = await open(
        reply(
          {
            state: 'ran',
            headline: 'Conformidade com o Harness: rodou e o modelo não apontou quebra de regra citável no diff.',
            details: ['2 regras ou skills usadas na conferência.'],
            notice
          },
          { run: run('used'), findings: [], rulesSent: ['a', 'b'], rulesNotApplicable: 0, omissions: [] }
        )
      );

      const row = judges.getByLabelText('Conformidade com o Harness');
      expect(within(row).getByText('Rodou')).toBeInTheDocument();
      expect(within(row).queryByText('Aprovada')).not.toBeInTheDocument();
    });

    it.each([
      [
        'falha do modelo',
        run('failed', 'MODEL_RESPONSE_INVALID'),
        'Conformidade com o Harness: não rodou, o modelo falhou.'
      ],
      ['rubrica vazia', run('skipped', 'RUBRIC_EMPTY'), 'Conformidade com o Harness: não rodou.'],
      ['regras que não se aplicam', run('skipped', 'RUBRIC_NOT_APPLICABLE'), 'Conformidade com o Harness: não rodou.']
    ])('%s aparece como não rodou, com aviso', async (_name, conformanceRun, headline) => {
      const judges = await open(
        reply(
          { state: 'not_run', headline, details: ['Motivo em português.'], notice },
          { run: conformanceRun, findings: [], rulesSent: [], rulesNotApplicable: 0, omissions: [] }
        )
      );

      const row = judges.getByLabelText('Conformidade com o Harness');
      expect(within(row).getByText('Não rodou')).toBeInTheDocument();
      expect(row).toHaveTextContent(headline);
      expect(row).toHaveTextContent('Motivo em português.');
    });
  });

  it('o aviso não repete o veredito no texto', async () => {
    renderPage(fakeEngine().client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    const notice = await screen.findByRole('alert');
    expect(notice).toHaveTextContent(/^Reprovada\s*1 problema confirmado e grave/);
    expect(notice).not.toHaveTextContent('Reprovada: ');
  });

  it('um erro tira da tela o relatório anterior', async () => {
    const options: { fail?: { code: string; message: string } } = {};
    renderPage(fakeEngine(options).client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();

    options.fail = { code: 'REVIEW_REF_NOT_FOUND', message: 'A referência base não existe neste repositório.' };
    await userEvent.type(screen.getByLabelText('Comparar com a base'), 'nao-existe');
    await userEvent.click(screen.getByRole('button', { name: 'Revisar a branch' }));

    expect(await screen.findByText('A referência base não existe neste repositório.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Problemas confirmados' })).not.toBeInTheDocument();
  });

  it('a branch só é revisada com a base escrita', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    const submit = await screen.findByRole('button', { name: 'Revisar a branch' });
    expect(submit).toBeDisabled();

    await userEvent.type(screen.getByLabelText('Comparar com a base'), 'main');
    await userEvent.click(submit);

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'branch',
      base: 'main'
    });
  });

  it('com o ambiente de uma tarefa a branch é a dela e as verificações autorizadas vão junto', async () => {
    const task = {
      taskId: 'tsk-1',
      key: 'ABC-1',
      kind: 'bugfix',
      risk: 'low',
      status: 'open',
      currentStep: 'tests',
      branch: 'spock/fix/abc-1-frete',
      pullRequest: null,
      requiredDone: 4,
      requiredTotal: 9,
      updatedAt: '2026-12-17T10:00:00Z'
    };
    const engine = fakeEngine({
      replies: { 'pipeline.task.list': { tasks: [task, { ...task, taskId: 'tsk-2', key: 'ABC-2', branch: null }] } }
    });
    renderPage(engine.client);
    const submit = await screen.findByRole('button', { name: 'Revisar a branch' });
    const environment = await screen.findByLabelText('Ambiente da tarefa');
    // Só a tarefa que já tem ambiente é oferecida.
    expect(within(environment).queryByRole('option', { name: /ABC-2/ })).not.toBeInTheDocument();

    await userEvent.type(screen.getByLabelText('Comparar com a base'), 'main');
    await userEvent.selectOptions(environment, 'tsk-1');
    await userEvent.click(screen.getByRole('checkbox', { name: /npm run test/ }));
    // Escolheu um comando do projeto e não autorizou: a branch da tarefa também não começa.
    expect(submit).toBeDisabled();
    await userEvent.click(screen.getByRole('checkbox', { name: /Autorizo rodar os comandos marcados/ }));
    await userEvent.click(submit);

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'branch',
      base: 'main',
      taskId: 'tsk-1',
      gates: ['test:.:npm'],
      gatesApproved: true
    });
  });

  it('sem o ambiente de uma tarefa a branch nunca leva verificações do projeto', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    await userEvent.click(await screen.findByRole('checkbox', { name: /npm run test/ }));
    await userEvent.click(screen.getByRole('checkbox', { name: /Autorizo rodar os comandos marcados/ }));

    await userEvent.type(screen.getByLabelText('Comparar com a base'), 'main');
    await userEvent.click(screen.getByRole('button', { name: 'Revisar a branch' }));

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'branch',
      base: 'main'
    });
  });

  it('o commit só é revisado com o hash escrito, sem verificações do projeto', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    const submit = await screen.findByRole('button', { name: 'Revisar o commit' });
    expect(submit).toBeDisabled();

    await userEvent.type(screen.getByLabelText('Revisar o commit'), 'abc1234');
    await userEvent.click(submit);

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'commit',
      commit: 'abc1234'
    });
  });

  it('o primeiro commit do repositório aparece como erro claro, sem relatório', async () => {
    renderPage(
      fakeEngine({
        fail: { code: 'REVIEW_ROOT_COMMIT', message: 'Este é o primeiro commit do repositório, sem commit anterior.' }
      }).client
    );

    await userEvent.type(await screen.findByLabelText('Revisar o commit'), 'abc1234');
    await userEvent.click(screen.getByRole('button', { name: 'Revisar o commit' }));

    expect(
      await screen.findByText('Este é o primeiro commit do repositório, sem commit anterior.')
    ).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Problemas confirmados' })).not.toBeInTheDocument();
  });

  it('mostra o motivo quando a pasta não é um repositório', async () => {
    const engine = fakeEngine({
      fail: { code: 'REVIEW_NOT_A_REPOSITORY', message: 'A pasta do projeto não é um repositório git.' }
    });
    renderPage(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    expect(await screen.findByText('Não foi possível concluir')).toBeInTheDocument();
    expect(screen.getByText(/não é um repositório git/)).toBeInTheDocument();
  });

  it('o modelo e as verificações do projeto só vão com a escolha e a autorização da pessoa', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    const start = await screen.findByRole('button', { name: 'Revisar alterações locais' });

    await userEvent.click(await screen.findByRole('checkbox', { name: /Incluir a revisão por modelo de IA/ }));
    await userEvent.type(screen.getByLabelText('Critérios de aceite (um por linha)'), 'Aplicar o desconto');
    await userEvent.click(screen.getByRole('checkbox', { name: /npm run test/ }));

    // Escolheu um comando do projeto e não autorizou: não dá para começar.
    expect(start).toBeDisabled();
    await userEvent.click(screen.getByRole('checkbox', { name: /Autorizo rodar os comandos marcados/ }));
    expect(start).toBeEnabled();
    await userEvent.click(start);

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'working_tree',
      useModel: true,
      requirements: 'Aplicar o desconto',
      gates: ['test:.:npm'],
      gatesApproved: true
    });
  });

  it('a conferência com as regras do Harness é uma opção própria, desligada, e vai sem a revisão por modelo', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    const start = await screen.findByRole('button', { name: 'Revisar alterações locais' });
    const option = await screen.findByRole('checkbox', { name: /Conferir se a alteração seguiu as regras do Harness/ });

    expect(option).not.toBeChecked();
    expect(screen.getByText(/Chamada a mais: regras e skills do Harness/)).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /Incluir a revisão por modelo de IA/ })).not.toBeChecked();

    await userEvent.click(option);
    await userEvent.click(start);

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.review.start')?.params).toEqual({
      projectId: loja.projectId,
      mode: 'working_tree',
      checkConformance: true
    });
  });

  describe('partindo de um item sincronizado', () => {
    const origin = {
      provider: 'jira',
      integrationId: 'pint-000000000001',
      key: 'APP-1',
      title: 'Cobrar frete por região',
      type: 'Story',
      url: 'https://acme.atlassian.net/browse/APP-1',
      syncedAsOf: '2026-11-30T10:00:00Z'
    };
    const summary = (key: string, hasCriteria: boolean) => ({
      integrationId: origin.integrationId,
      provider: 'jira',
      providerName: 'Jira',
      source: 'APP',
      key,
      title: key === 'APP-1' ? origin.title : 'Corrigir cadastro',
      type: 'Story',
      status: 'In Progress',
      statusCategory: 'inProgress',
      url: origin.url,
      hasDescription: true,
      hasCriteria
    });
    const replies = (criteria: string[], extra: Record<string, unknown> = {}) => ({
      'quality.item.list': {
        result: { items: [summary('APP-1', true), summary('APP-3', false)], total: 2, asOf: origin.syncedAsOf }
      },
      'quality.item.criteria': {
        result: {
          origin,
          criteria,
          method: criteria.length > 0 ? 'section' : 'none',
          truncated: false,
          note: criteria.length > 0 ? null : 'A descrição não traz uma seção de critérios.',
          complete: true,
          ...extra
        }
      }
    });

    it('preenche os critérios com os do item, deixa editar e manda só a referência do item', async () => {
      const engine = fakeEngine({ replies: replies(['CEP válido calcula o frete', 'Valor sai em reais']) });
      renderPage(engine.client);
      await userEvent.click(await screen.findByRole('checkbox', { name: /Incluir a revisão por modelo de IA/ }));

      await userEvent.click(screen.getByRole('button', { name: 'Escolher um item sincronizado' }));
      const list = await screen.findByRole('list', { name: 'Itens sincronizados' });
      expect(within(list).getByText('Tem critérios')).toBeInTheDocument();
      expect(within(list).getByText('Sem seção de critérios')).toBeInTheDocument();
      await userEvent.click(screen.getByRole('button', { name: 'Usar o item APP-1' }));

      expect(
        await screen.findByText(/2 critério\(s\) inferido\(s\) da seção de critérios de aceite/)
      ).toBeInTheDocument();
      const field = screen.getByLabelText('Critérios de aceite (um por linha)');
      expect(field).toHaveValue('CEP válido calcula o frete\nValor sai em reais');
      await userEvent.type(field, '\nO frete aparece antes do pagamento');

      await userEvent.click(screen.getByRole('button', { name: 'Revisar alterações locais' }));
      await screen.findByRole('region', { name: 'Problemas confirmados' });

      const params = engine.calls.find((call) => call.method === 'quality.review.start')?.params;
      expect(params).toMatchObject({
        useModel: true,
        requirements: 'CEP válido calcula o frete\nValor sai em reais\nO frete aparece antes do pagamento',
        item: { integrationId: origin.integrationId, key: 'APP-1' }
      });
      expect(JSON.stringify(params)).not.toContain('Cobrar frete');
    });

    it('item sem critérios reconhecíveis diz por quê e não apaga o que a pessoa já tinha escrito', async () => {
      const engine = fakeEngine({ replies: replies([]) });
      renderPage(engine.client);
      await userEvent.click(await screen.findByRole('checkbox', { name: /Incluir a revisão por modelo de IA/ }));
      await userEvent.type(screen.getByLabelText('Critérios de aceite (um por linha)'), 'Aplicar o desconto');

      await userEvent.click(screen.getByRole('button', { name: 'Escolher um item sincronizado' }));
      await userEvent.click(await screen.findByRole('button', { name: 'Usar o item APP-3' }));

      expect(await screen.findByText('A descrição não traz uma seção de critérios.')).toBeInTheDocument();
      expect(screen.getByLabelText('Critérios de aceite (um por linha)')).toHaveValue('Aplicar o desconto');
    });

    it('avisa quando a sincronização da fonte não terminou e deixa tirar o item', async () => {
      const engine = fakeEngine({ replies: replies(['CEP válido calcula o frete'], { complete: false }) });
      renderPage(engine.client);
      await userEvent.click(await screen.findByRole('checkbox', { name: /Incluir a revisão por modelo de IA/ }));
      await userEvent.click(screen.getByRole('button', { name: 'Escolher um item sincronizado' }));
      await userEvent.click(await screen.findByRole('button', { name: 'Usar o item APP-1' }));

      expect(await screen.findByText(/A última sincronização desta fonte não terminou/)).toBeInTheDocument();

      await userEvent.click(screen.getByRole('button', { name: 'Tirar o item' }));
      await userEvent.click(screen.getByRole('button', { name: 'Revisar alterações locais' }));
      await screen.findByRole('region', { name: 'Problemas confirmados' });

      const params = engine.calls.find((call) => call.method === 'quality.review.start')?.params;
      expect(params).not.toHaveProperty('item');
      expect(params).toHaveProperty('requirements', 'CEP válido calcula o frete');
    });

    it('sem modelo configurado, o item não pode ser escolhido', async () => {
      const engine = fakeEngine({ modelAvailable: false, replies: replies([]) });
      renderPage(engine.client);

      expect(await screen.findByRole('button', { name: 'Escolher um item sincronizado' })).toBeDisabled();
    });

    it('o relatório mostra de que item os critérios partiram', async () => {
      const withOrigin = { ...reviewFixture, review: { ...reviewFixture.review, origin } };
      const engine = fakeEngine({ replies: { 'quality.review.start': withOrigin } });
      renderPage(engine.client);
      await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

      expect(await screen.findByLabelText('Item de origem da revisão')).toHaveTextContent('APP-1');
      expect(screen.getByLabelText('Item de origem da revisão')).toHaveTextContent('Cobrar frete por região');
    });
  });

  it('a consulta de vulnerabilidades diz o que sai do computador e só vai com a escolha da pessoa', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    const start = await screen.findByRole('button', { name: 'Revisar alterações locais' });
    const option = await screen.findByRole('checkbox', { name: /Consultar vulnerabilidades das dependências/ });

    expect(option).not.toBeChecked();
    expect(screen.getByText(/nomes e versões alterados/)).toBeInTheDocument();
    expect(screen.getByText(/Sem caminhos nem código/)).toBeInTheDocument();

    await userEvent.click(start);
    await screen.findByRole('region', { name: 'Problemas confirmados' });
    await userEvent.click(option);
    await userEvent.click(start);

    const calls = engine.calls.filter((call) => call.method === 'quality.review.start');
    expect(calls[0]?.params).toEqual({ projectId: loja.projectId, mode: 'working_tree' });
    expect(calls[1]?.params).toEqual({ projectId: loja.projectId, mode: 'working_tree', scanDependencies: true });
  });

  it('mostra o resultado da consulta de vulnerabilidades, inclusive quando ela não respondeu', async () => {
    const scan = (state: string, failureCode: string | null) => ({
      ...reviewFixture,
      review: {
        ...reviewFixture.review,
        dependencyScan: {
          state,
          source: 'osv.dev',
          packages: 3,
          affected: 1,
          advisories: 2,
          ecosystems: ['npm'],
          truncated: false,
          failureCode
        }
      }
    });
    const used = renderPage(fakeEngine({ replies: { 'quality.review.start': scan('used', null) } }).client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    expect(await screen.findByRole('region', { name: 'Vulnerabilidades das dependências' })).toHaveTextContent(
      '3 pacote(s) com versão consultados em osv.dev: 1 com vulnerabilidade conhecida'
    );
    used.unmount();

    const failed = renderPage(fakeEngine({ replies: { 'quality.review.start': scan('failed', 'NETWORK') } }).client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    expect(await screen.findByRole('region', { name: 'Vulnerabilidades das dependências' })).toHaveTextContent(
      'não respondeu (NETWORK). Ela não rodou, e isso não é aprovação.'
    );
    failed.unmount();

    renderPage(fakeEngine({ replies: { 'quality.review.start': scan('nothing', null) } }).client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    const section = await screen.findByRole('region', { name: 'Vulnerabilidades das dependências' });
    expect(section).toHaveTextContent('nada foi enviado');
    expect(section).not.toHaveTextContent('foi enviada ao serviço');
  });

  it('sem provedor de IA a opção do modelo fica desligada e diz o que fazer', async () => {
    renderPage(fakeEngine({ modelAvailable: false }).client);

    const model = await screen.findByRole('checkbox', { name: /Incluir a revisão por modelo de IA/ });

    expect(model).toBeDisabled();
    expect(
      screen.getByRole('checkbox', { name: /Conferir se a alteração seguiu as regras do Harness/ })
    ).toBeDisabled();
    // Uma explicação para cada opção que depende do provedor.
    expect(screen.getAllByText(/Configure um provedor de IA em Configurações/)).toHaveLength(2);
  });

  it('descartar um achado exige a justificativa e a decisão aparece ao lado do achado, que continua lá', async () => {
    const decided = {
      ...reviewFixture,
      decisions: [
        {
          findingId: 'f-000000000001',
          decision: 'dismissed_false_positive',
          justification: 'chave de exemplo do guia, inventada',
          decidedAt: '2026-11-28T12:00:00Z',
          reviewId: reviewFixture.review.id
        }
      ]
    };
    const engine = fakeEngine({ replies: { 'quality.finding.decide': decided } });
    renderPage(engine.client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    await userEvent.click(
      await screen.findByRole('button', { name: 'Descartar o achado Credencial de um provedor no código alterado' })
    );
    const register = screen.getByRole('button', { name: 'Registrar' });
    expect(register).toBeDisabled();
    await userEvent.type(screen.getByLabelText('Justificativa'), 'chave de exemplo do guia, inventada');
    await userEvent.click(register);

    expect(await screen.findByText('Descartado como falso positivo')).toBeInTheDocument();
    expect(screen.getByText(/chave de exemplo do guia, inventada/)).toBeInTheDocument();
    expect(screen.getByText('Credencial de um provedor no código alterado')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.finding.decide')?.params).toEqual({
      projectId: loja.projectId,
      reviewId: reviewFixture.review.id,
      findingId: 'f-000000000001',
      decision: 'dismissed_false_positive',
      justification: 'chave de exemplo do guia, inventada'
    });
  });

  it('um achado crítico não oferece aceitar o risco, e um médio oferece', async () => {
    renderPage(fakeEngine().client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    await screen.findByRole('region', { name: 'Problemas confirmados' });

    expect(
      screen.queryByRole('button', { name: 'Aceitar o risco do achado Credencial de um provedor no código alterado' })
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: 'Aceitar o risco do achado Erro engolido por um tratamento vazio' })
    ).toBeInTheDocument();
  });

  it('aprovar a entrega só abre quando nada bloqueia, e a assinatura é registrada', async () => {
    const ready = { ...reviewFixture, status: { ...reviewFixture.status, openBlocking: 0, readyForDelivery: true } };
    const signed = {
      ...ready,
      status: {
        ...ready.status,
        delivery: {
          reviewId: reviewFixture.review.id,
          decision: 'approved',
          justification: 'conferi o relatório inteiro',
          decidedAt: '2026-11-28T12:00:00Z'
        }
      }
    };
    const blocked = fakeEngine();
    const { unmount } = renderPage(blocked.client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    await userEvent.type(
      await screen.findByLabelText('Justificativa da decisão sobre a entrega'),
      'conferi o relatório inteiro'
    );
    expect(screen.getByRole('button', { name: 'Aprovar a entrega' })).toBeDisabled();
    unmount();

    const engine = fakeEngine({ replies: { 'quality.review.start': ready, 'quality.delivery.decide': signed } });
    renderPage(engine.client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    await userEvent.type(
      await screen.findByLabelText('Justificativa da decisão sobre a entrega'),
      'conferi o relatório inteiro'
    );
    await userEvent.click(screen.getByRole('button', { name: 'Aprovar a entrega' }));

    expect(await screen.findByText('Entrega aprovada por você')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'quality.delivery.decide')?.params).toEqual({
      projectId: loja.projectId,
      reviewId: reviewFixture.review.id,
      decision: 'approved',
      justification: 'conferi o relatório inteiro'
    });
    // O veredito do motor continua o dele.
    expect(screen.getAllByText('Reprovada').length).toBeGreaterThanOrEqual(1);
  });

  it('monta o pedido de correção com as regras que o agente não pode quebrar e para no limite de tentativas', async () => {
    const brief = (stopped: boolean) => ({
      brief: {
        reviewId: reviewFixture.review.id,
        attempt: stopped ? 4 : 1,
        maxAttempts: 3,
        stopped,
        items: [],
        constraints: ['Não remova testes.'],
        text: stopped
          ? 'O limite de 3 tentativas foi atingido.'
          : '# Correções pedidas\n## Regras que não mudam\n- Não remova testes.'
      }
    });
    const first = fakeEngine({ replies: { 'quality.review.brief': brief(false) } });
    const { unmount } = renderPage(first.client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Montar o pedido de correção' }));

    expect(await screen.findByLabelText('Pedido de correção')).toHaveTextContent('Não remova testes.');
    expect(screen.getByText('Tentativa 1 de 3')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Copiar o pedido' })).toBeInTheDocument();
    unmount();

    const stopped = fakeEngine({ replies: { 'quality.review.brief': brief(true) } });
    renderPage(stopped.client);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Montar o pedido de correção' }));

    expect(await screen.findByText('Limite de tentativas')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copiar o pedido' })).not.toBeInTheDocument();
  });

  it('mostra o resultado de cada verificação, o que o modelo viu e os critérios', async () => {
    const extras = {
      ...reviewFixture,
      review: {
        ...reviewFixture.review,
        gates: [
          {
            id: 'test:.:npm',
            kind: 'test',
            tool: 'npm',
            command: 'npm run test',
            directory: '.',
            origin: 'script "test" do package.json',
            state: 'failed',
            exitCode: 1,
            durationMs: 1200,
            summary: 'Terminou com código 1 em 1,2 s.',
            logTail: 'expected 2 to be 3'
          }
        ],
        requirements: [
          {
            index: 1,
            text: 'Aplicar o desconto',
            status: 'unknown',
            path: null,
            line: null,
            excerpt: null,
            note: 'sem evidência'
          }
        ],
        modelRuns: [
          {
            purpose: 'review',
            state: 'used',
            model: 'modelo-x',
            modelVersion: 'v1',
            promptHash: 'abc',
            inputTokens: 100,
            outputTokens: 20,
            accepted: 1,
            discarded: 2,
            failureCode: null
          }
        ]
      }
    };
    renderPage(fakeEngine({ replies: { 'quality.review.start': extras } }).client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    const gates = await screen.findByRole('region', { name: 'Verificações do projeto' });
    expect(within(gates).getByText('Falhou')).toBeInTheDocument();
    expect(within(gates).getByLabelText('Saída de npm run test')).toHaveTextContent('expected 2 to be 3');
    expect(screen.getByRole('region', { name: 'Critérios de aceite' })).toHaveTextContent('Sem evidência');
    expect(screen.getByRole('region', { name: 'Uso do modelo de IA' })).toHaveTextContent('2 descartada(s)');
  });

  it('o que bloqueia só porque o projeto pediu aparece à parte, dizendo de quem é a escolha', async () => {
    const base = reviewFixture.review.findings[0]!;
    const byProject = {
      ...reviewFixture,
      review: {
        ...reviewFixture.review,
        findings: [
          {
            ...base,
            id: 'f-000000000001',
            title: 'Método async void',
            confidence: 'heuristic',
            severity: 'medium',
            mode: 'blocking'
          },
          {
            ...base,
            id: 'f-000000000002',
            title: 'Aviso comum',
            confidence: 'heuristic',
            severity: 'medium',
            mode: 'warning'
          },
          {
            ...base,
            id: 'f-000000000003',
            title: 'Só informa',
            confidence: 'heuristic',
            severity: 'medium',
            mode: 'informative'
          }
        ]
      }
    };
    renderPage(fakeEngine({ replies: { 'quality.review.start': byProject } }).client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar alterações locais' }));

    const blocking = await screen.findByRole('region', { name: 'Bloqueiam por regra do projeto' });
    expect(within(blocking).getByText('Método async void')).toBeInTheDocument();
    expect(blocking).toHaveTextContent('Bloqueia por regra do projeto');
    expect(within(screen.getByRole('region', { name: 'A conferir' })).getByText('Aviso comum')).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Recomendações' })).getByText('Só informa')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Problemas confirmados' })?.textContent).not.toContain(
      'Método async void'
    );
  });

  it('lista o histórico e abre uma revisão anterior', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: /^Abrir a revisão de / }));

    expect(await screen.findByRole('region', { name: 'Problemas confirmados' })).toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'quality.review.detail')).toBe(true);
  });

  describe('lições dos agentes', () => {
    it('mostra as propostas, as aprovadas e as reaparecidas do projeto, lidas da fixture do motor', async () => {
      const engine = fakeEngine();
      renderPage(engine.client);

      expect(await screen.findByText('Qualidade (1 revisão)')).toBeVisible();
      const metrics = await screen.findByRole('list', { name: 'Lições dos agentes' });

      const item = (label: string) => within(metrics).getByText(label).closest('li')!;
      expect(item('Propostas')).toHaveTextContent('1');
      expect(item('Propostas')).toHaveTextContent('0 recusadas pela pessoa');
      expect(item('Esperando a pessoa')).toHaveTextContent('no máximo 20 de uma vez');
      expect(item('Aprovadas')).toHaveTextContent('1');
      expect(item('Reaparecidas')).toHaveTextContent('1');
      expect(item('Reaparecidas')).toHaveTextContent('voltaram como evidência em outra sessão');
      expect(screen.getByText(/Reaparecida conta entregas de contexto à IDE/)).toBeInTheDocument();
      expect(engine.calls.find((call) => call.method === 'timeline.traces')?.params).toEqual({
        projectId: loja.projectId,
        limit: 1
      });
    });

    it('reaparecidas sem dado diz "Sem dado" e a razão, nunca zero', async () => {
      const engine = fakeEngine({
        replies: {
          'timeline.traces': { ...tracesFixture, lessons: { ...tracesFixture.lessons, reappearedApproved: null } }
        }
      });
      renderPage(engine.client);

      const metrics = await screen.findByRole('list', { name: 'Lições dos agentes' });
      const reappeared = within(metrics).getByText('Reaparecidas').closest('li')!;

      expect(reappeared).toHaveTextContent('Sem dado');
      expect(reappeared).toHaveTextContent('as entregas de contexto não puderam ser lidas');
      expect(reappeared).not.toHaveTextContent(/^Reaparecidas0/);
      expect(within(reappeared).queryByText('0')).toBeNull();
    });

    it('sem o registro de conhecimento diz que não há dado, em vez de mostrar números zerados', async () => {
      renderPage(fakeEngine({ replies: { 'timeline.traces': { ...tracesFixture, lessons: null } } }).client);

      expect(
        await screen.findByText(
          'O registro de conhecimento não pôde ser lido, então não há como contar as lições deste projeto.'
        )
      ).toBeInTheDocument();
      expect(screen.queryByRole('list', { name: 'Lições dos agentes' })).toBeNull();
    });
  });
  describe('verificações que o agente pode rodar', () => {
    const authorized = {
      ...gate,
      authorization: 'authorized',
      authorizedAt: '2026-12-18T10:00:00Z',
      lastRun: {
        state: 'passed',
        exitCode: 0,
        durationMs: 1200,
        summary: 'passou em 1,2 s',
        ranAt: '2026-12-18T10:05:00Z',
        client: 'claude-code'
      }
    };

    it('lista o que o motor achou, sem autorização, e autoriza só quando a pessoa clica', async () => {
      const engine = fakeEngine({
        replies: { 'quality.checks.authorize': { checks: [authorized], runLimit: 3 } }
      });
      renderPage(engine.client);

      await userEvent.click(await screen.findByText('Verificações que o agente pode rodar na tarefa'));
      const list = await screen.findByRole('list', { name: 'Verificações que o agente pode rodar' });
      expect(within(list).getByText('Não autorizada')).toBeInTheDocument();
      expect(within(list).getByText(/Nunca rodou pelo agente/)).toBeInTheDocument();
      expect(engine.calls.some((call) => call.method === 'quality.checks.authorize')).toBe(false);

      await userEvent.click(within(list).getByRole('button', { name: 'Autorizar npm run test' }));

      expect(await within(list).findByText('Autorizada')).toBeInTheDocument();
      expect(within(list).getByText(/passou em 1,2 s/)).toBeInTheDocument();
      expect(engine.calls.find((call) => call.method === 'quality.checks.authorize')?.params).toEqual({
        projectId: loja.projectId,
        gateId: 'test:.:npm'
      });
    });

    it('revoga a autorização, e o comando que mudou pede a confirmação de novo', async () => {
      const engine = fakeEngine({
        replies: {
          'quality.checks.list': { checks: [{ ...authorized, authorization: 'changed' }], runLimit: 3 },
          'quality.checks.authorize': { checks: [authorized], runLimit: 3 },
          'quality.checks.revoke': {
            checks: [{ ...gate, authorization: 'none', authorizedAt: null, lastRun: null }],
            runLimit: 3
          }
        }
      });
      renderPage(engine.client);

      await userEvent.click(await screen.findByText('Verificações que o agente pode rodar na tarefa'));
      const list = await screen.findByRole('list', { name: 'Verificações que o agente pode rodar' });
      expect(within(list).getByText('Comando mudou: autorize de novo')).toBeInTheDocument();

      await userEvent.click(within(list).getByRole('button', { name: 'Autorizar npm run test' }));
      await userEvent.click(await within(list).findByRole('button', { name: 'Revogar npm run test' }));

      expect(await within(list).findByText('Não autorizada')).toBeInTheDocument();
      expect(engine.calls.some((call) => call.method === 'quality.checks.revoke')).toBe(true);
    });
  });
});
