import designFixture from '@contracts/fixtures/idea/design.json';
import scaffoldFixture from '@contracts/fixtures/engineering/scaffold.json';
import draftFixture from '@contracts/fixtures/idea/draft.json';
import planFixture from '@contracts/fixtures/idea/plan.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { IdeaPage } from '../idea-page';

const loja = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };
const IDEA = 'Um app para lojistas acompanharem pedidos e avisarem o cliente da entrega.';

const passed = [{ id: 'shape', label: 'Tem o que precisa', passed: true, detail: null }];
const drafts = {
  specification: draftFixture,
  architecture: {
    stage: 'architecture',
    artifact: {
      style: 'Monólito modular',
      summary: 'Uma API e um painel.',
      components: [{ id: 'CMP-01', name: 'Pedidos', responsibility: 'Guarda os pedidos.', requirements: ['REQ-01'] }]
    },
    checks: passed,
    valid: true,
    attempts: 1,
    inputTokens: 900,
    outputTokens: 300
  },
  backlog: {
    stage: 'backlog',
    artifact: {
      epics: [
        {
          id: 'EPIC-01',
          title: 'Ciclo do pedido',
          stories: [
            {
              id: 'US-01',
              title: 'Como lojista, quero registrar pedidos',
              requirements: ['REQ-01'],
              acceptance: ['Dado um pedido novo, quando salvo, então aparece'],
              estimate: 'P'
            }
          ]
        }
      ]
    },
    checks: passed,
    valid: true,
    attempts: 1,
    inputTokens: 1000,
    outputTokens: 500
  }
} as const;

function fakeEngine(
  options: { draft?: (stage: string) => object | Error; design?: () => object; scaffold?: () => object } = {}
) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      const body = params as Record<string, unknown>;
      calls.push({ method, params: body });
      if (method === 'idea.draft') {
        const stage = body.stage as keyof typeof drafts;
        const reply = options.draft?.(stage) ?? drafts[stage];
        if (reply instanceof Error) throw reply;
        return schema.parse(reply);
      }
      if (method === 'project.design') return schema.parse(options.design?.() ?? designFixture);
      if (method === 'project.scaffold') return schema.parse(options.scaffold?.() ?? scaffoldFixture);
      const runId = body.runId as string | undefined;
      const reply: Record<string, unknown> = {
        'idea.plan': planFixture,
        'idea.save': { runId: 'run-idea-1' },
        'harness.revert': { runId: 'run-rev-1' },
        'run.snapshot': {
          runId,
          projectId: loja.projectId,
          kind: 'idea',
          state: 'completed',
          lastSeq: 2,
          events: [],
          result:
            runId === 'run-idea-1'
              ? { runId, kind: 'idea', outcome: 'completed', files: [], error: null }
              : { outcome: 'completed' }
        }
      };
      return schema.parse(reply[method]);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

function renderPage(client: EngineClient, references: string[] = []) {
  return render(
    <AppProviders>
      <MemoryRouter>
        <IdeaPage client={client} project={loja} references={references} />
      </MemoryRouter>
    </AppProviders>
  );
}

// O escopo mais curto que libera a geração: o Spock cria os dois e não há sistema para integrar.
async function answerScope() {
  await userEvent.click(screen.getByRole('radio', { name: 'Frontend e backend' }));
  await userEvent.click(screen.getByRole('radio', { name: 'Não' }));
}

// Colar, e não digitar letra a letra: a ideia é longa e o teste só precisa do texto no campo.
async function describeIdea() {
  await pasteIdea();
  await answerScope();
  await userEvent.click(screen.getByRole('button', { name: 'Gerar especificação' }));
}

describe('Da ideia ao projeto', () => {
  it('leva a ideia por especificação, arquitetura e backlog, com aprovação em cada etapa, e grava os documentos', async () => {
    const engine = fakeEngine();
    const { container } = renderPage(engine.client);

    await describeIdea();
    expect(screen.getByText('Projetos (Loja)')).toBeVisible();
    const spec = await screen.findByRole('region', { name: '1. Especificação' });
    expect(within(spec).getByText('Passou nas verificações')).toBeInTheDocument();
    const requirement = within(within(spec).getByRole('list', { name: 'Requisitos' })).getAllByRole('listitem')[1]!;
    expect(requirement).toHaveTextContent('REQ-02');
    expect(requirement).toHaveTextContent('Obrigatório');
    expect(requirement).toHaveTextContent('Quando o pedido sair para entrega, o sistema deve avisar o cliente.');
    expect(within(spec).getByRole('list', { name: 'Verificações do motor' })).toHaveTextContent('Passou:');
    await expectNoA11yViolations(container);

    await userEvent.click(within(spec).getByRole('button', { name: 'Aprovar e seguir' }));
    expect(screen.getByLabelText(/Sua ideia/)).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Gerar arquitetura' }));
    const architecture = await screen.findByRole('region', { name: '2. Arquitetura' });
    expect(architecture).toHaveTextContent('CMP-01 Pedidos');
    expect(engine.calls.filter((call) => call.method === 'idea.draft')[1]?.params).toMatchObject({
      stage: 'architecture',
      idea: IDEA,
      specification: draftFixture.artifact
    });

    await userEvent.click(within(architecture).getByRole('button', { name: 'Aprovar e seguir' }));
    await userEvent.click(screen.getByRole('button', { name: 'Gerar backlog' }));
    const backlog = await screen.findByRole('region', { name: '3. Backlog' });
    await userEvent.click(within(backlog).getByRole('button', { name: 'Aprovar e seguir' }));

    await userEvent.click(screen.getByRole('button', { name: 'Revisar os documentos' }));
    const review = await screen.findByRole('region', { name: 'Revisar os documentos' });
    expect(within(review).getByLabelText('Diferenças em .spock/arquitetura/especificacao.md')).toBeInTheDocument();
    expect(engine.calls.some((call) => call.method === 'idea.save')).toBe(false);

    await userEvent.click(within(review).getByRole('button', { name: 'Gravar documentos' }));
    await userEvent.click(screen.getByRole('button', { name: 'Gravar' }));

    expect(await screen.findByText('Documentos gravados')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'configurar o Harness' })).toHaveAttribute('href', '/configurar');
    expect(engine.calls.find((call) => call.method === 'idea.save')?.params).toMatchObject({
      projectId: loja.projectId,
      planId: planFixture.planId,
      backlog: drafts.backlog.artifact
    });

    await userEvent.click(screen.getByRole('button', { name: 'Desfazer gravação' }));
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));
    expect(await screen.findByText('A gravação anterior foi desfeita.')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'harness.revert')?.params).toEqual({
      projectId: loja.projectId,
      runId: 'run-idea-1'
    });
    // O fluxo inteiro, das três etapas ao desfazer, passa de dezenas de cliques.
  }, 20_000);

  const colors = { primary: '#0F6E6A', background: '#F4F7F8' };
  const proposal = (id: string, name: string, density: string) => ({
    id,
    name,
    summary: 'Cores da proposta',
    radius: 8,
    density,
    light: colors,
    dark: colors
  });
  const withThemes =
    (extra: object = {}) =>
    (stage: string) =>
      stage === 'architecture'
        ? {
            ...drafts.architecture,
            artifact: {
              ...drafts.architecture.artifact,
              designSystem: { choice: 'kit' },
              themeProposals: [
                proposal('kit', 'Padrão do kit', 'comfortable'),
                proposal('petroleo', 'Petróleo', 'compact')
              ],
              ...extra
            }
          }
        : drafts[stage as keyof typeof drafts];

  async function reachArchitecture() {
    await describeIdea();
    const spec = await screen.findByRole('region', { name: '1. Especificação' });
    await userEvent.click(within(spec).getByRole('button', { name: 'Aprovar e seguir' }));
    await userEvent.click(screen.getByRole('button', { name: 'Gerar arquitetura' }));
    return screen.findByRole('region', { name: '2. Arquitetura' });
  }

  it('só aprova a arquitetura depois que a pessoa escolhe o tema, e a escolha segue marcada como dela', async () => {
    const engine = fakeEngine({ draft: withThemes() });
    const { container } = renderPage(engine.client);
    const architecture = await reachArchitecture();

    const approve = within(architecture).getByRole('button', { name: 'Aprovar e seguir' });
    expect(approve).toBeDisabled();
    expect(
      within(architecture)
        .getAllByRole('radio')
        .filter((radio) => (radio as HTMLInputElement).checked)
    ).toEqual([]);

    await userEvent.click(within(architecture).getByRole('radio', { name: /Petróleo/ }));
    const brand = within(architecture).getByLabelText('Cor da marca (opcional)');
    await userEvent.type(brand, 'azul');
    expect(approve).toBeDisabled();
    expect(architecture).toHaveTextContent('Use o formato #RRGGBB');
    await userEvent.clear(brand);
    await expectNoA11yViolations(container);
    await userEvent.click(approve);

    await userEvent.click(screen.getByRole('button', { name: 'Gerar backlog' }));
    const sent = engine.calls.filter((call) => call.method === 'idea.draft')[2]!.params.architecture as Record<
      string,
      unknown
    >;
    expect(sent.designSystem).toEqual({
      choice: 'kit',
      theme: { proposal: 'petroleo', mode: 'system', density: 'compact', chosenBy: 'pessoa' }
    });
    expect(sent).not.toHaveProperty('themeProposals');
  });

  it('traz marcado o tema que a pessoa já tinha gravado no projeto', async () => {
    const savedTheme = { proposal: 'petroleo', mode: 'dark', density: 'compact', brand: '#123456' };
    const engine = fakeEngine({ draft: withThemes({ savedTheme }) });
    renderPage(engine.client);
    const architecture = await reachArchitecture();

    expect(within(architecture).getByRole('radio', { name: /Petróleo/ })).toBeChecked();
    expect(within(architecture).getByLabelText('Cor da marca (opcional)')).toHaveValue('#123456');
    expect(within(architecture).getByRole('button', { name: 'Aprovar e seguir' })).toBeEnabled();
  });

  it('etapa que não passou nas verificações não pode ser aprovada e pode ser gerada de novo', async () => {
    const failing = {
      ...draftFixture,
      valid: false,
      attempts: 2,
      checks: [{ id: 'coverage', label: 'Todo requisito tem ao menos uma história', passed: false, detail: 'REQ-02' }]
    };
    const engine = fakeEngine({ draft: () => failing });
    renderPage(engine.client);

    await describeIdea();
    const spec = await screen.findByRole('region', { name: '1. Especificação' });
    expect(within(spec).getByText('Não passou')).toBeInTheDocument();
    expect(spec).toHaveTextContent('Falhou: Todo requisito tem ao menos uma história (REQ-02)');
    expect(within(spec).queryByRole('button', { name: 'Aprovar e seguir' })).not.toBeInTheDocument();

    await userEvent.click(within(spec).getByRole('button', { name: 'Gerar de novo' }));
    expect(engine.calls.filter((call) => call.method === 'idea.draft')).toHaveLength(2);
  });

  it('sem modelo configurado, mostra o motivo e onde configurar', async () => {
    renderPage(
      fakeEngine({ draft: () => new EngineError('MODEL_NOT_CONFIGURED', 'Nenhum modelo está configurado.') }).client
    );

    await describeIdea();

    expect(await screen.findByText('Nenhum modelo está configurado.')).toBeInTheDocument();
    await userEvent.click(screen.getByText('Modelo, tokens e execuções'));
    expect(screen.getByRole('link', { name: 'Conexões › Modelos de IA' })).toHaveAttribute('href', '/conexoes/modelos');
  });

  it('só segue para o escopo com uma ideia descrita', async () => {
    renderPage(fakeEngine().client);

    await userEvent.type(screen.getByLabelText(/Sua ideia/), 'curta');

    expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Gerar especificação' })).not.toBeInTheDocument();
  });
});

// A ideia é o primeiro passo: com ela descrita, "Continuar" leva às perguntas do escopo.
async function pasteIdea() {
  await userEvent.click(screen.getByLabelText(/Sua ideia/));
  await userEvent.paste(IDEA);
  await userEvent.click(screen.getByRole('button', { name: 'Continuar' }));
}

describe('Passos da tela', () => {
  it('começa só pela ideia, segue para o escopo e deixa voltar ao que já foi feito', async () => {
    renderPage(fakeEngine().client);
    const steps = screen.getByRole('list', { name: 'Etapas de Da ideia ao projeto' });

    expect(within(steps).getByText('Ideia').closest('li')).toHaveAttribute('aria-current', 'step');
    expect(screen.queryByRole('group', { name: '1. O que o Spock deve criar?' })).not.toBeInTheDocument();

    await pasteIdea();

    expect(within(steps).getByText('Escopo').closest('li')).toHaveAttribute('aria-current', 'step');
    expect(screen.queryByLabelText(/Sua ideia/)).not.toBeInTheDocument();
    expect(screen.getByRole('group', { name: '1. O que o Spock deve criar?' })).toBeInTheDocument();

    await userEvent.click(within(steps).getByRole('button', { name: 'Voltar para a etapa Ideia' }));
    expect(screen.getByLabelText(/Sua ideia/)).toHaveValue(IDEA);
  });

  it('o caminho sem chave fica recolhido no passo do escopo', async () => {
    renderPage(fakeEngine().client);
    await pasteIdea();

    const agent = screen.getByText('Prefiro usar o meu agente, sem chave').closest('details');
    expect(agent).not.toHaveAttribute('open');
    expect(within(agent!).getByRole('button', { name: 'Ler o que o agente gravou' })).toBeInTheDocument();
  });

  it('depois de gerar, a ideia e o escopo se recolhem e a etapa aprovada fica guardada', async () => {
    renderPage(fakeEngine().client);
    await describeIdea();
    const spec = await screen.findByRole('region', { name: '1. Especificação' });
    const steps = screen.getByRole('list', { name: 'Etapas de Da ideia ao projeto' });

    expect(screen.getByText('Ideia e escopo').closest('details')).not.toHaveAttribute('open');
    expect(within(steps).getByText('Especificação').closest('li')).toHaveAttribute('aria-current', 'step');
    expect(within(steps).queryByRole('button', { name: /Voltar para a etapa/ })).not.toBeInTheDocument();

    await userEvent.click(within(spec).getByRole('button', { name: 'Aprovar e seguir' }));

    expect(screen.getByText('1. Especificação, aprovada').closest('details')).not.toHaveAttribute('open');
    expect(within(steps).getByText('Arquitetura').closest('li')).toHaveAttribute('aria-current', 'step');
  });
});

describe('Escopo do projeto', () => {
  it('pergunta o que criar, o sistema existente e onde o código vive, e só libera a geração com tudo respondido', async () => {
    const { container } = renderPage(fakeEngine().client);
    await pasteIdea();
    const generate = screen.getByRole('button', { name: 'Gerar especificação' });

    const scope = screen.getByRole('region', { name: 'Escopo do projeto' });
    expect(within(scope).getByRole('group', { name: '1. O que o Spock deve criar?' })).toBeInTheDocument();
    expect(
      within(scope).getByRole('group', { name: '2. Já existe um sistema ou API para integrar?' })
    ).toBeInTheDocument();
    expect(within(scope).getByRole('group', { name: '3. Onde o código do projeto vive?' })).toBeInTheDocument();
    expect(scope).toHaveTextContent('Se o backend já existe, escolha "Só o frontend"');
    expect(within(scope).getByRole('radio', { name: 'Nesta pasta local' })).toBeChecked();
    expect(generate).toBeDisabled();
    expect(within(scope).getByRole('status')).toHaveTextContent(
      'Para gerar, falta responder: o que o Spock deve criar; se já existe um sistema para integrar.'
    );
    await expectNoA11yViolations(container);

    await userEvent.click(within(scope).getByRole('radio', { name: 'Frontend e backend' }));
    await userEvent.click(within(scope).getByRole('radio', { name: 'Não' }));
    expect(generate).toBeEnabled();
    expect(within(scope).queryByRole('status')).not.toBeInTheDocument();
  });

  it('com só o frontend, o sistema existente é obrigatório e a localização é conferida antes de enviar', async () => {
    renderPage(fakeEngine().client);
    await pasteIdea();
    const generate = screen.getByRole('button', { name: 'Gerar especificação' });

    await userEvent.click(screen.getByRole('radio', { name: 'Só o frontend' }));
    await userEvent.click(screen.getByRole('radio', { name: 'Não' }));
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Com só o frontend, é preciso informar o sistema ou a API que já existe'
    );
    expect(generate).toBeDisabled();

    await userEvent.click(screen.getByRole('radio', { name: 'Sim: swagger/openapi' }));
    expect(screen.getByRole('status')).toHaveTextContent('falta responder: o endereço do Swagger');
    await userEvent.click(screen.getByLabelText('Endereço do Swagger/OpenAPI'));
    await userEvent.paste('https://usuario:segredo@api-pedidos.exemplo.com/swagger.json');
    expect(
      screen.getByText('Não coloque usuário e senha no endereço; use a credencial do git ou do provedor.')
    ).toBeInTheDocument();
    expect(generate).toBeDisabled();

    await userEvent.clear(screen.getByLabelText('Endereço do Swagger/OpenAPI'));
    await userEvent.paste('https://api-pedidos.exemplo.com/swagger/v1/swagger.json');
    expect(generate).toBeEnabled();
  });

  it('manda o escopo em toda etapa e o resume no topo depois de gerar', async () => {
    const engine = fakeEngine();
    renderPage(engine.client, ['loja-antiga']);
    await pasteIdea();

    await userEvent.click(screen.getByRole('radio', { name: 'Só o frontend' }));
    await userEvent.click(screen.getByRole('radio', { name: 'Sim: pasta local' }));
    await userEvent.click(screen.getByLabelText('Pasta do backend existente'));
    await userEvent.paste('C:\\codigo\\api-pedidos');
    await userEvent.click(screen.getByRole('radio', { name: 'Num repositório remoto que já existe' }));
    await userEvent.click(screen.getByLabelText('Endereço do repositório'));
    await userEvent.paste('git@github.com:loja-nova/painel.git');
    await userEvent.click(screen.getByRole('combobox', { name: /Projeto de referência visual/ }));
    await userEvent.click(await screen.findByRole('option', { name: 'loja-antiga' }));
    await userEvent.click(screen.getByRole('button', { name: 'Gerar especificação' }));

    const spec = await screen.findByRole('region', { name: '1. Especificação' });
    expect(spec).toBeInTheDocument();
    const scope = {
      create: 'frontend',
      existingApi: { kind: 'local', location: 'C:\\codigo\\api-pedidos' },
      repository: { where: 'existing-remote', url: 'git@github.com:loja-nova/painel.git' },
      visualReference: 'loja-antiga'
    };
    expect(engine.calls.find((call) => call.method === 'idea.draft')?.params).toMatchObject({
      stage: 'specification',
      scope
    });

    const summary = screen.getByRole('list', { name: 'Escopo decidido' });
    expect(summary).toHaveTextContent('O Spock cria: só o frontend.');
    expect(summary).toHaveTextContent('Sistema existente (pasta local): C:\\codigo\\api-pedidos');
    expect(summary).toHaveTextContent(
      'Código do projeto: num repositório remoto que já existe: git@github.com:loja-nova/painel.git.'
    );
    expect(summary).toHaveTextContent('Referência visual: loja-antiga.');
    expect(screen.queryByRole('group', { name: '1. O que o Spock deve criar?' })).not.toBeInTheDocument();

    await userEvent.click(within(spec).getByRole('button', { name: 'Aprovar e seguir' }));
    await userEvent.click(screen.getByRole('button', { name: 'Gerar arquitetura' }));
    await screen.findByRole('region', { name: '2. Arquitetura' });
    expect(engine.calls.filter((call) => call.method === 'idea.draft')[1]?.params).toMatchObject({
      stage: 'architecture',
      scope
    });
  }, 20_000);

  it('o pedido para o agente da sessão leva o escopo respondido, ou manda o agente perguntar', async () => {
    renderPage(fakeEngine().client);
    await pasteIdea();
    const prompt = () => (screen.getByLabelText('Pedido para o agente') as HTMLTextAreaElement).value;

    expect(prompt()).toContain('me pergunte o escopo');

    await userEvent.click(screen.getByRole('radio', { name: 'Só o backend' }));
    await userEvent.click(screen.getByRole('radio', { name: 'Não' }));

    expect(prompt()).toContain('O escopo que decidi (grave em "scope" do arquivo, sem mudar):');
    expect(prompt()).toContain('"create":"backend"');
  });

  it('no modo sessão, o escopo gravado pelo agente vem no arquivo e aparece como resumo', async () => {
    const scope = {
      create: 'frontend',
      existingApi: { kind: 'openapi', location: 'https://api-pedidos.exemplo.com/swagger.json' }
    };
    const engine = fakeEngine({ design: () => ({ design: { ...validDesign().design, scope } }) });
    renderPage(engine.client);
    await pasteIdea();

    await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));

    expect(await screen.findByRole('list', { name: 'Escopo decidido' })).toHaveTextContent(
      'Sistema existente (swagger/openapi)'
    );
  });
});

function withoutAnalysis(artifact: unknown) {
  const rest = { ...(artifact as Record<string, unknown>) };
  delete rest.interfaceAnalysis;
  delete rest.themeProposals;
  return rest;
}

// O arquivo do agente com a arquitetura corrigida: a opção do backend volta a ser a que os fatores favorecem.
function validDesign() {
  const design = structuredClone(designFixture.design);
  const architecture = design.stages[1]!;
  architecture.valid = true;
  architecture.checks = architecture.checks.map((check) => ({ ...check, passed: true, detail: null }));
  const stack = (architecture.artifact as { stack: { option: string }[] }).stack;
  stack[0]!.option = '.NET';
  return { design: { ...design, valid: true } };
}

describe('Da ideia ao projeto pelo agente da sessão (sem chave)', () => {
  it('monta o pedido com a ideia, lê o que o agente gravou e grava depois de aprovar etapa por etapa', async () => {
    const engine = fakeEngine({ design: validDesign });
    const { container } = renderPage(engine.client);

    await pasteIdea();
    const prompt = (screen.getByLabelText('Pedido para o agente') as HTMLTextAreaElement).value;
    expect(prompt).toContain('spock_project_design_prepare');
    expect(prompt).toContain(`A ideia:\n${IDEA}`);

    await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));
    const spec = await screen.findByRole('region', { name: '1. Especificação' });
    const architecture = screen.getByRole('region', { name: '2. Arquitetura' });
    expect(spec).toHaveTextContent('Escrita pelo agente da sua sessão');
    expect(architecture).toHaveTextContent('Critério: pergunta 10.4 do catálogo, opção .NET, fatores F1, F2');
    expect(architecture).toHaveTextContent('Descartado: Node/TS');
    expect(architecture).toHaveTextContent('F1 (10.4-conhecimento-da-equipe, favorece .NET)');
    expect(screen.queryByRole('region', { name: 'Sem chave: pelo agente da sua sessão' })).not.toBeInTheDocument();
    await expectNoA11yViolations(container);

    // As três etapas chegam juntas, mas a aprovação segue a ordem.
    expect(within(architecture).getByRole('button', { name: 'Aprovar e seguir' })).toBeDisabled();
    await userEvent.click(within(spec).getByRole('button', { name: 'Aprovar e seguir' }));
    await userEvent.click(within(architecture).getByRole('radio', { name: /Grafite neutro/ }));
    await userEvent.click(within(architecture).getByRole('button', { name: 'Aprovar e seguir' }));
    const backlog = screen.getByRole('region', { name: '3. Backlog' });
    await userEvent.click(within(backlog).getByRole('button', { name: 'Aprovar e seguir' }));
    expect(screen.queryByRole('button', { name: /^Gerar/ })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Revisar os documentos' }));
    const review = await screen.findByRole('region', { name: 'Revisar os documentos' });
    await userEvent.click(within(review).getByRole('button', { name: 'Gravar documentos' }));
    await userEvent.click(screen.getByRole('button', { name: 'Gravar' }));

    expect(await screen.findByText('Documentos gravados')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'idea.save')?.params).toMatchObject({
      idea: designFixture.design.idea,
      architecture: {
        ...withoutAnalysis(validDesign().design.stages[1]!.artifact),
        designSystem: { theme: { proposal: 'neutro', chosenBy: 'pessoa' } }
      }
    });
    // A análise do formato é calculada pelo motor: a tela não a devolve como se fosse decisão.
    expect(JSON.stringify(engine.calls.find((call) => call.method === 'idea.save')?.params)).not.toContain(
      'interfaceAnalysis'
    );
    expect(engine.calls.some((call) => call.method === 'idea.draft')).toBe(false);
  }, 20_000);

  it('mostra o formato da interface que o Spock decidiu: tipo, navegação, padrão por recurso, motivo e perguntas em aberto', async () => {
    // O contrato chama o recurso por um identificador: a tela mostra o nome que o produto vai usar.
    const engine = fakeEngine({
      design: () => {
        const read = validDesign();
        const artifact = read.design.stages[1]!.artifact as {
          interfaceAnalysis: { resources: { label?: string }[] };
        };
        artifact.interfaceAnalysis.resources[0]!.label = 'Encomendas';
        return read;
      }
    });
    const { container } = renderPage(engine.client);
    await pasteIdea();

    await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));
    const architecture = await screen.findByRole('region', { name: '2. Arquitetura' });
    const format = within(architecture).getByRole('region', { name: 'Formato da interface' });

    expect(format).toHaveTextContent('SPA autenticada (painel)');
    expect(format).toHaveTextContent('Barra superior');
    expect(format).toHaveTextContent('Recomendado pelo Spock');
    expect(format).toHaveTextContent('Sem contrato da API: campos estimados');
    const resources = within(format).getByRole('list', { name: 'Padrão por recurso' });
    expect(within(resources).getAllByRole('listitem')).toHaveLength(1);
    expect(resources).toHaveTextContent('Encomendas');
    expect(resources).toHaveTextContent('criar em gaveta lateral');
    expect(resources).toHaveTextContent('campos estimados');
    expect(format).toHaveTextContent('2 perguntas em aberto sobre o formato');
    expect(format).toHaveTextContent('Por enquanto o Spock assumiu: 5 campos: gaveta lateral para criar e editar.');
    expect(format).toHaveTextContent('interfaceLayout');
    // A estrutura de pastas do código decidida junto: estilo, framework, onde a tela e o service moram.
    const structure = within(format).getByRole('list', { name: 'Pastas por domínio' });
    expect(format).toHaveTextContent('Estrutura de pastas do código');
    expect(format).toHaveTextContent('Pastas por feature');
    expect(format).toHaveTextContent('1 domínio, service em cada um');
    expect(structure).toHaveTextContent('src/features/ciclo-do-pedido');
    expect(structure).toHaveTextContent('Pedido (src/features/ciclo-do-pedido/pedido)');
    expect(structure).toHaveTextContent('Service em src/features/ciclo-do-pedido/service');
    expect(format).toHaveTextContent('src/test/architecture.test.ts');
    await expectNoA11yViolations(container);

    // O backlog repete só o resumo, sem a lista por recurso.
    const backlog = screen.getByRole('region', { name: '3. Backlog' });
    expect(within(backlog).getByRole('region', { name: 'Formato da interface (resumo)' })).toBeInTheDocument();
    expect(within(backlog).queryByRole('list', { name: 'Padrão por recurso' })).not.toBeInTheDocument();
  });

  it('etapa do agente que não passou não pode ser aprovada, e ler de novo busca o arquivo outra vez', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    await pasteIdea();

    await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));
    const architecture = await screen.findByRole('region', { name: '2. Arquitetura' });
    expect(within(architecture).getByText('Não passou')).toBeInTheDocument();
    expect(architecture).toHaveTextContent(
      'Falhou: A opção de cada escolha é a que os fatores citados favorecem (mesmos fatores, mesma escolha), ou a escolha explica a exceção (backend: os fatores citados favorecem .NET, não outra; ajuste a opção ou escreva a exceção)'
    );
    expect(within(architecture).queryByRole('button', { name: 'Aprovar e seguir' })).not.toBeInTheDocument();

    await userEvent.click(within(architecture).getByRole('button', { name: 'Ler de novo' }));
    expect(engine.calls.filter((call) => call.method === 'project.design')).toHaveLength(2);
  });

  it('diz quando o agente ainda não gravou nada e quando o arquivo não serve', async () => {
    let reply: object = {
      design: { ...designFixture.design, found: false, idea: null, checks: [], stages: [], valid: false }
    };
    renderPage(fakeEngine({ design: () => reply }).client);
    await pasteIdea();

    await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));
    expect(await screen.findByText('Nada gravado ainda')).toBeInTheDocument();
    expect(screen.getByText('.spock/project-design.json')).toBeInTheDocument();

    reply = {
      design: {
        ...designFixture.design,
        idea: null,
        checks: [{ id: 'json', label: 'O arquivo é um objeto JSON', passed: false, detail: null }],
        stages: [],
        valid: false
      }
    };
    await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));
    expect(await screen.findByText('O arquivo do agente não serve ainda')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Verificações do arquivo' })).toHaveTextContent(
      'O arquivo é um objeto JSON'
    );
    expect(screen.queryByRole('region', { name: '1. Especificação' })).not.toBeInTheDocument();
  });

  it('ler de novo um arquivo que sumiu ou não serve descarta as etapas e as aprovações e diz o que falhou', async () => {
    let reply: object = validDesign();
    renderPage(fakeEngine({ design: () => reply }).client);
    await pasteIdea();
    const readAgain = () =>
      userEvent.click(
        within(screen.getByRole('region', { name: '2. Arquitetura' })).getByRole('button', { name: 'Ler de novo' })
      );
    const approveSpecification = async () => {
      await userEvent.click(screen.getByRole('button', { name: 'Ler o que o agente gravou' }));
      const spec = await screen.findByRole('region', { name: '1. Especificação' });
      await userEvent.click(within(spec).getByRole('button', { name: 'Aprovar e seguir' }));
      expect(screen.getByText('1. Especificação, aprovada')).toBeInTheDocument();
    };

    await approveSpecification();
    reply = { design: { ...designFixture.design, found: false, idea: null, checks: [], stages: [], valid: false } };
    await readAgain();

    expect(await screen.findByText('Nada gravado ainda')).toBeInTheDocument();
    expect(screen.queryByText('1. Especificação, aprovada')).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: '2. Arquitetura' })).not.toBeInTheDocument();
    // A tela volta ao escopo, e o aviso fica dentro do caminho sem chave: ele precisa abrir sozinho.
    expect(screen.getByText('Prefiro usar o meu agente, sem chave').closest('details')).toHaveAttribute('open');

    reply = validDesign();
    await approveSpecification();
    reply = {
      design: {
        ...designFixture.design,
        idea: null,
        checks: [{ id: 'json', label: 'O arquivo é um objeto JSON', passed: false, detail: null }],
        stages: [],
        valid: false
      }
    };
    await readAgain();

    expect(await screen.findByText('O arquivo do agente não serve ainda')).toBeInTheDocument();
    expect(screen.queryByText('1. Especificação, aprovada')).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: '2. Arquitetura' })).not.toBeInTheDocument();
  }, 20_000);
});

describe('Criar o projeto (MV-6)', () => {
  it('mostra as versões com o motivo, os passos, o pedido para o agente e a conferência dos arquivos', async () => {
    const { container } = renderPage(fakeEngine().client);

    const section = await screen.findByRole('region', { name: 'Criar o projeto' });
    const versions = await within(section).findByRole('list', { name: 'Versões escolhidas' });
    expect(versions).toHaveTextContent('.NET 10.0.15 (linha 10.0, lts, suporte até 2028-11-14): LTS ativa mais nova');
    expect(versions).toHaveTextContent('Vite 8.3.8');
    expect(within(section).getByRole('list', { name: 'Passos de criação' })).toHaveTextContent(
      'Criar a API (backend): dotnet new webapi -n LojaNova.Api -o src/LojaNova.Api -f net10.0'
    );
    expect(within(section).getByRole('list', { name: 'Passos de criação' })).toHaveTextContent(
      'Gravar a fachada http (frontend): grava src/shared/api/http.ts'
    );
    expect(within(section).getByRole('list', { name: 'Passos de criação' })).toHaveTextContent(
      'Instalar axios, zod e TanStack Query nas versões do plano (frontend): npm install --save-exact axios@1.21.1'
    );
    expect((within(section).getByLabelText('Pedido de criação para o agente') as HTMLTextAreaElement).value).toContain(
      'spock_project_scaffold_prepare'
    );
    const checks = within(section).getByRole('list', { name: 'Conferência da criação' });
    expect(checks).toHaveTextContent('Passou: frontend/.nvmrc fixa o Node 26.13.1');
    expect(checks).toHaveTextContent('Falta: frontend/package.json fixa react e react-dom em 19.3.1, sem faixa');
    expect(within(section).getByText('1 de 29')).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('mostra o escopo que o esqueleto seguiu', async () => {
    const scoped = {
      scaffold: {
        ...scaffoldFixture.scaffold,
        plan: {
          ...scaffoldFixture.scaffold.plan,
          frontendDirectory: '.',
          scope: {
            create: 'frontend',
            existingApi: {
              kind: 'openapi',
              location: 'https://api-pedidos.exemplo.com/swagger.json',
              auth: { kind: 'api-key-header', header: 'X-Admin-Api-Key' }
            },
            repository: {
              where: 'existing-remote',
              url: 'https://github.com/loja-nova/painel.git',
              layout: 'dedicated'
            }
          }
        }
      }
    };
    renderPage(fakeEngine({ scaffold: () => scoped }).client);

    const section = await screen.findByRole('region', { name: 'Criar o projeto' });
    const scope = await within(section).findByRole('list', { name: 'Escopo do esqueleto' });
    expect(scope).toHaveTextContent('O Spock cria: só o frontend.');
    expect(scope).toHaveTextContent(
      'Autenticação do sistema existente: chave no cabeçalho X-Admin-Api-Key, sem renovação de sessão.'
    );
    expect(scope).toHaveTextContent('Organização do repositório: repositório só deste projeto (o app fica na raiz).');
    expect(within(section).getByText('O frontend nasce na raiz do repositório.')).toBeInTheDocument();
  });

  it('diz o que impede a criação quando a stack não é suportada', async () => {
    const unsupported = {
      scaffold: {
        ...scaffoldFixture.scaffold,
        plan: {
          ...scaffoldFixture.scaffold.plan,
          supported: false,
          problems: ['Angular (frontend) ainda não é criado pelo Spock.']
        }
      }
    };
    renderPage(fakeEngine({ scaffold: () => unsupported }).client);

    expect(await screen.findByText('Ainda não dá para criar o projeto')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'O que impede a criação' })).toHaveTextContent('Angular (frontend)');
  });
});
