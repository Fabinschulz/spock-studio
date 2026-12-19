import reviewFixture from '@contracts/fixtures/context/review.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { useEffect, type ReactNode } from 'react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { ProjectSelectionProvider, useProjectSelectionContext } from '@/features/project-selection';
import { handoffState, readReturnTarget } from '@/shared/routing';
import { workflowStartParamsSchema, workflowStartResultSchema } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import { diagnosticsFixture, ideFixture } from '@/test/ide-diagnostics-fixture';

import { GOAL_EXAMPLES } from '../domain/goal-examples';
import { EngineeringRequestPage } from '../engineering-request-page';

const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'EmpregaNetAPI', displayPath: '~\\EmpregaNetAPI' };

function AutoPick({ children }: { children: ReactNode }) {
  const { pick, selected } = useProjectSelectionContext();
  useEffect(() => {
    if (!selected) void pick();
  }, [pick, selected]);
  return children;
}

type Model = { configured: boolean } | 'erro';

/** Nenhuma ferramenta de IA ligada ao Spock neste projeto: o motor respondeu e não há nada. */
const NO_TOOL = diagnosticsFixture({
  ides: [
    ideFixture({ id: 'claude-code', name: 'Claude Code', configured: false }),
    ideFixture({ id: 'cursor', name: 'Cursor', configured: false }),
    ideFixture({ id: 'codex', name: 'Codex CLI', configured: false })
  ]
});

function clientFor(
  runId: string,
  model: Model = { configured: false },
  review: object | Error = reviewFixture,
  diagnostics: object | 'erro' = NO_TOOL
): EngineClient & { calls: Array<{ method: string; params: unknown }> } {
  const calls: Array<{ method: string; params: unknown }> = [];
  return {
    calls,
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === 'model.status') {
        if (model === 'erro') throw new Error('motor fora do ar');
        return schema.parse({ configured: model.configured, provider: model.configured ? 'openai' : '' });
      }
      if (method === 'ide.diagnostics') {
        if (diagnostics === 'erro') throw new Error('motor fora do ar');
        return schema.parse({ diagnostics });
      }
      if (method === 'context.review') {
        if (review instanceof Error) throw review;
        return schema.parse(review);
      }
      if (method === 'workflow.start') {
        workflowStartParamsSchema.parse(params);
        return schema.parse(workflowStartResultSchema.parse({ runId }));
      }
      throw new Error(method);
    },
    async onEvent() {
      return () => undefined;
    }
  };
}

/** O destino do atalho "Configurar MCP": mostra de onde a pessoa veio e devolve o que a tela de origem entregou. */
function IdeStub() {
  const { state } = useLocation();
  const target = readReturnTarget(state);
  return (
    <div data-testid="ide">
      <span>{target ? `origem: ${target.to} | ${target.label} | ${target.requestText ?? ''}` : 'sem origem'}</span>
    </div>
  );
}

/** A coluna da direita, "Antes de iniciar": o que vai acontecer, à vista o tempo todo. */
const summary = () => screen.getByRole('region', { name: 'Antes de iniciar' });

function renderPage(client: EngineClient, handoff?: string, bootId?: string) {
  const entry = handoff ? { pathname: '/pedido', state: handoffState(handoff, undefined, bootId) } : '/pedido';
  return render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn().mockResolvedValue(project) }}>
        <MemoryRouter initialEntries={[entry]}>
          <AutoPick>
            <Routes>
              <Route path="/pedido" element={<EngineeringRequestPage client={client} />} />
              <Route path="/execucao/:runId" element={<div data-testid="exec">Execução</div>} />
              <Route path="/agentes/ide" element={<IdeStub />} />
            </Routes>
          </AutoPick>
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

const FIRST_EXAMPLE = GOAL_EXAMPLES[0]!;

describe('Pedido de engenharia', () => {
  it('chama workflow.start com contrato e redireciona para a execução', async () => {
    const client = clientFor('run-eng-1');
    renderPage(client);

    const goal = await screen.findByPlaceholderText(/descrever impacto/i);
    await userEvent.type(goal, 'descrever o serviço de autenticação');
    await userEvent.click(screen.getByRole('button', { name: /^Iniciar pedido$/ }));

    expect(await screen.findByTestId('exec')).toBeInTheDocument();
    expect(client.calls.filter((call) => call.method === 'workflow.start')).toEqual([
      {
        method: 'workflow.start',
        params: {
          projectId: 'p-aaaaaaaaaaaa',
          input: { goal: 'descrever o serviço de autenticação', impact: true }
        }
      }
    ]);
  });

  it('quem chega pela entrada de pedidos encontra o objetivo preenchido, e nada começa sem o clique', async () => {
    const client = clientFor('run-eng-2');
    renderPage(client, 'trocar o contrato de autenticação');

    expect(await screen.findByRole('textbox', { name: /Objetivo/ })).toHaveValue('trocar o contrato de autenticação');
    expect(client.calls.some((call) => call.method === 'workflow.start')).toBe(false);

    await userEvent.click(screen.getByRole('button', { name: /^Iniciar pedido$/ }));

    expect(await screen.findByTestId('exec')).toBeInTheDocument();
  });

  it('o Boot que preparou o pedido segue até a execução e a tarefa do ciclo', async () => {
    const client = clientFor('run-eng-3');
    renderPage(client, 'Atuar na tarefa APP-12: trocar o contrato', 'boot-0123456789ab');

    await screen.findByRole('textbox', { name: /Objetivo/ });
    await userEvent.click(screen.getByRole('button', { name: /^Iniciar pedido$/ }));
    expect(await screen.findByTestId('exec')).toBeInTheDocument();

    const start = client.calls.find((call) => call.method === 'workflow.start')!;
    expect(start.params).toMatchObject({ input: { bootId: 'boot-0123456789ab' } });
    const open = client.calls.find((call) => call.method === 'pipeline.task.open')!;
    expect(open.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      key: 'APP-12',
      runId: 'run-eng-3',
      bootId: 'boot-0123456789ab'
    });
  });

  it('sem Boot de origem o pedido segue sem o campo', async () => {
    const client = clientFor('run-eng-4');
    renderPage(client, 'Atuar na tarefa APP-12: trocar o contrato');

    await screen.findByRole('textbox', { name: /Objetivo/ });
    await userEvent.click(screen.getByRole('button', { name: /^Iniciar pedido$/ }));
    await screen.findByTestId('exec');

    expect(client.calls.find((call) => call.method === 'workflow.start')!.params).not.toHaveProperty('input.bootId');
    expect(client.calls.find((call) => call.method === 'pipeline.task.open')!.params).not.toHaveProperty('bootId');
  });

  it('sem modelo configurado a opção fica desligada e leva a Conexões › Modelos', async () => {
    const client = clientFor('run-eng-2', { configured: false });
    renderPage(client);

    const option = await screen.findByRole('checkbox', { name: /Usar o modelo de IA/ });
    const model = await screen.findByRole('region', { name: 'Modelo de IA do motor' });
    expect(within(model).getByText('Falta configurar · opcional')).toBeInTheDocument();
    expect(within(model).getByText(/nada é enviado ao provedor/)).toBeInTheDocument();
    expect(option).toBeDisabled();
    expect(option).not.toBeChecked();
    expect(within(model).getByRole('button', { name: 'Configurar modelo' })).toBeInTheDocument();
    expect(within(summary()).getByText('Nada sai do seu computador')).toBeInTheDocument();
  });

  it('se o motor não responde sobre o modelo, a opção também não é oferecida', async () => {
    const client = clientFor('run-eng-3', 'erro');
    renderPage(client);

    const option = await screen.findByRole('checkbox', { name: /Usar o modelo de IA/ });
    const model = await screen.findByRole('region', { name: 'Modelo de IA do motor' });
    expect(within(model).getByText('Falta configurar · opcional')).toBeInTheDocument();
    expect(option).toBeDisabled();
  });

  it('com modelo configurado a opção começa desmarcada, avisa o que sai do computador e só então vai no pedido', async () => {
    const client = clientFor('run-eng-4', { configured: true });
    renderPage(client);

    const option = await screen.findByRole('checkbox', { name: /Usar o modelo de IA/ });
    await waitFor(() => expect(option).toBeEnabled());
    expect(option).not.toBeChecked();
    expect(option).toHaveAccessibleDescription(/Opcional\. Exige modelo em Conexões › Modelos de IA/);
    expect(within(summary()).getByText('Nada sai do seu computador')).toBeInTheDocument();
    const model = screen.getByRole('region', { name: 'Modelo de IA do motor' });
    expect(within(model).getByText('Configurado')).toBeInTheDocument();
    expect(within(model).getByRole('button', { name: 'Gerenciar modelos' })).toBeInTheDocument();

    await userEvent.type(screen.getByPlaceholderText(/descrever impacto/i), 'avaliar o módulo de cobrança');
    await userEvent.click(option);
    expect(within(summary()).getByText('O pedido e os trechos recuperados vão ao provedor')).toBeInTheDocument();
    expect(within(summary()).queryByText('Nada sai do seu computador')).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: /^Iniciar pedido$/ }));

    expect(await screen.findByTestId('exec')).toBeInTheDocument();
    const start = client.calls.find((call) => call.method === 'workflow.start');
    expect(start?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      input: { goal: 'avaliar o módulo de cobrança', impact: true, useModel: true }
    });
  });

  it('separa a ferramenta de IA ligada por MCP do modelo do motor, cada uma com o seu estado', async () => {
    renderPage(clientFor('run-eng-8', { configured: true }, reviewFixture, NO_TOOL));

    const connections = await screen.findByRole('list', { name: 'Conexões de IA' });
    const tool = within(connections).getByRole('region', { name: 'Sua ferramenta de IA (MCP)' });
    const model = within(connections).getByRole('region', { name: 'Modelo de IA do motor' });

    expect(await within(tool).findByText('Falta configurar · opcional')).toBeInTheDocument();
    expect(within(tool).getByText('A ferramenta consulta o Spock')).toBeInTheDocument();
    expect(within(tool).getByText('Em Agentes de IA › Usar na IDE')).toBeInTheDocument();
    expect(within(model).getByText('O Spock consulta o provedor')).toBeInTheDocument();
    expect(within(model).getByText('Em Conexões › Modelos de IA')).toBeInTheDocument();
    expect(await within(model).findByText('Configurado')).toBeInTheDocument();
  });

  it('quem já configurou o MCP vê a ferramenta como configurada, mesmo sem modelo', async () => {
    renderPage(clientFor('run-eng-9', { configured: false }, reviewFixture, diagnosticsFixture()));

    const tool = await screen.findByRole('region', { name: 'Sua ferramenta de IA (MCP)' });
    expect(await within(tool).findByText('Configurado: Claude Code, Cursor')).toBeInTheDocument();
    expect(within(tool).getByText(/Última consulta ao Spock em/)).toBeInTheDocument();
    expect(within(tool).getByRole('button', { name: 'Ver configuração do MCP' })).toBeInTheDocument();
    const model = screen.getByRole('region', { name: 'Modelo de IA do motor' });
    expect(await within(model).findByText('Falta configurar · opcional')).toBeInTheDocument();
  });

  it('se o motor não diz o estado do MCP, não afirma que falta configurar', async () => {
    renderPage(clientFor('run-eng-10', { configured: true }, reviewFixture, 'erro'));

    const tool = await screen.findByRole('region', { name: 'Sua ferramenta de IA (MCP)' });
    expect(await within(tool).findByText('Não foi possível conferir agora')).toBeInTheDocument();
    expect(within(tool).queryByText(/Falta configurar/)).not.toBeInTheDocument();
  });

  it('Configurar MCP leva à aba da IDE dizendo de onde a pessoa veio e levando o objetivo já escrito', async () => {
    renderPage(clientFor('run-eng-11'));

    await userEvent.type(await screen.findByPlaceholderText(/descrever impacto/i), 'ajustar o frete');
    await userEvent.click(screen.getByRole('button', { name: 'Configurar MCP' }));

    expect(await screen.findByTestId('ide')).toHaveTextContent(
      'origem: engineeringRequest | o pedido de engenharia | ajustar o frete'
    );
  });

  it('revisa o contexto antes de iniciar: tokens por etapa, orçamento e o que ficou de fora', async () => {
    const client = clientFor('run-eng-5');
    const { container } = renderPage(client);

    await userEvent.type(await screen.findByPlaceholderText(/descrever impacto/i), '  Corrigir o frete  ');
    await userEvent.click(screen.getByRole('button', { name: 'Ver o que será enviado' }));

    const panel = await screen.findByRole('region', { name: 'Contexto do pedido' });
    expect(screen.getByRole('dialog', { name: 'O que será enviado' })).toContainElement(panel);
    expect(client.calls.find((call) => call.method === 'context.review')?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      goal: 'Corrigir o frete'
    });
    expect(within(panel).getByText('Cabe no orçamento')).toBeInTheDocument();
    expect(panel).toHaveTextContent('2.850 / 20.000');
    expect(within(panel).getByText(/Nenhum modelo configurado/)).toBeInTheDocument();
    await userEvent.click(within(panel).getByText(/Cada etapa do fluxo/));
    expect(panel).toHaveTextContent('Planejamento: 411 de entrada e até 1.024 de resposta');
    expect(panel).toHaveTextContent('Trechos do projeto: 200');
    expect(panel).toHaveTextContent('src/frete.cs · 200 tokens');
    await userEvent.click(within(panel).getByText('O que ficou de fora'));
    expect(panel).toHaveTextContent('Não couberam no bloco de trechos: src/carrinho.cs');
    expect(panel).toHaveTextContent('1 arquivo ainda não foi indexado');
    expect(client.calls.some((call) => call.method === 'workflow.start')).toBe(false);
    await expectNoA11yViolations(container);
  });

  it('avisa quando uma etapa passa do orçamento e conta exato com modelo da OpenAI', async () => {
    const over = {
      ...reviewFixture,
      model: { configured: true, provider: 'openai', model: 'gpt-4o-mini' },
      counting: { exact: true, method: 'Contagem exata com o tokenizador do gpt-4o-mini.' },
      plannedTokens: 21100,
      calls: reviewFixture.calls.map((call, index) => ({ ...call, withinBudget: index === 0 }))
    };
    renderPage(clientFor('run-eng-6', { configured: true }, over));

    await userEvent.type(await screen.findByPlaceholderText(/descrever impacto/i), 'frete');
    await userEvent.click(screen.getByRole('button', { name: 'Ver o que será enviado' }));

    const panel = await screen.findByRole('region', { name: 'Contexto do pedido' });
    expect(within(panel).getByText('Passa do orçamento')).toBeInTheDocument();
    expect(panel).toHaveTextContent('Contagem exata para gpt-4o-mini.');
    await userEvent.click(within(panel).getByText(/Cada etapa do fluxo/));
    expect(within(panel).getAllByText(/Esta etapa passa do orçamento/)).toHaveLength(1);
  });

  it('se a revisão falha, diz o motivo sem impedir o pedido', async () => {
    renderPage(
      clientFor(
        'run-eng-7',
        { configured: false },
        new EngineError('AI_RUNTIME_UNAVAILABLE', 'O runtime de IA não está disponível.')
      )
    );

    await userEvent.type(await screen.findByPlaceholderText(/descrever impacto/i), 'frete');
    await userEvent.click(screen.getByRole('button', { name: 'Ver o que será enviado' }));

    expect(await screen.findByText(/O runtime de IA não está disponível/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Fechar a prévia' }));
    await waitFor(() => expect(screen.getByRole('button', { name: /^Iniciar pedido$/ })).toBeEnabled());
  });

  it('mostra as duas opções à vista, com a consequência escrita de cada estado, e a troca vai no pedido', async () => {
    const client = clientFor('run-eng-12');
    renderPage(client);

    const impact = await screen.findByRole('switch', { name: 'Analisar o impacto técnico' });
    const approval = screen.getByRole('switch', { name: 'Pausar antes de concluir' });
    expect(impact).toBeChecked();
    expect(approval).not.toBeChecked();
    expect(impact).toHaveAccessibleDescription(/O resultado inclui o que a mudança afeta no código/);
    expect(approval).toHaveAccessibleDescription(/O Spock conclui a análise e apresenta o resultado/);
    expect(screen.getByText('Resumo: com análise de impacto · sem pausa para aprovação.')).toBeInTheDocument();

    await userEvent.click(impact);
    await userEvent.click(approval);

    expect(impact).not.toBeChecked();
    expect(approval).toBeChecked();
    expect(impact).toHaveAccessibleDescription('Só o plano e as evidências; sem lista de impacto.');
    expect(approval).toHaveAccessibleDescription(/A execução para no fim e espera a sua decisão/);
    expect(screen.getByText('Resumo: sem análise de impacto · pausa para aprovação.')).toBeInTheDocument();

    await userEvent.type(screen.getByPlaceholderText(/descrever impacto/i), 'mapear a cobrança');
    await userEvent.click(screen.getByRole('button', { name: /^Iniciar pedido$/ }));
    await screen.findByTestId('exec');
    expect(client.calls.find((call) => call.method === 'workflow.start')?.params).toEqual({
      projectId: 'p-aaaaaaaaaaaa',
      input: { goal: 'mapear a cobrança', requiresApproval: true }
    });
  });

  it('a garantia de gravação é constante: aparece fixa, sem interruptor', async () => {
    renderPage(clientFor('run-eng-13'));

    const guarantee = await screen.findByText('Nada é gravado no repositório sem a sua aprovação');
    expect(guarantee).toBeVisible();
    expect(screen.getAllByRole('switch')).toHaveLength(2);
  });

  it('a coluna da direita mostra o projeto, os passos com quem faz cada um e não traz o "Como funciona"', async () => {
    renderPage(clientFor('run-eng-14'));

    const side = await screen.findByRole('region', { name: 'Antes de iniciar' });
    expect(within(side).getByText('EmpregaNetAPI')).toBeInTheDocument();
    expect(within(side).getByText('~\\EmpregaNetAPI')).toBeInTheDocument();
    expect(within(side).getByRole('button', { name: 'Configurar projeto' })).toBeInTheDocument();
    const steps = within(side).getByRole('region', { name: 'O que acontece ao iniciar' });
    expect(within(steps).getAllByText('Spock')).toHaveLength(2);
    expect(within(steps).getByText('Você')).toBeInTheDocument();
    expect(screen.queryByText('Como funciona')).not.toBeInTheDocument();
  });

  it('o objetivo mostra o contador, a etiqueta Obrigatório e os exemplos só com o campo vazio', async () => {
    renderPage(clientFor('run-eng-15'));

    const goal = await screen.findByPlaceholderText(/descrever impacto/i);
    expect(screen.getByText('Obrigatório')).toBeInTheDocument();
    expect(screen.getByText('0 caracteres')).toBeInTheDocument();
    const examples = screen.getByRole('group', { name: 'Exemplos de objetivo' });
    expect(within(examples).getAllByRole('button')).toHaveLength(3);

    await userEvent.click(within(examples).getAllByRole('button')[0]!);
    expect(goal).toHaveValue(FIRST_EXAMPLE);
    expect(screen.getByText(`${FIRST_EXAMPLE.length} caracteres`)).toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Exemplos de objetivo' })).not.toBeInTheDocument();
  });

  it('sem objetivo, nada inicia nem mostra a prévia, e a dica diz o que falta', async () => {
    renderPage(clientFor('run-eng-16'));

    expect(await screen.findByRole('button', { name: /^Iniciar pedido$/ })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Ver o que será enviado' })).toBeDisabled();
    expect(screen.getByText(/Descreva o objetivo para iniciar/)).toBeInTheDocument();
  });

  it('a prévia abre numa gaveta, com a página inteira acessível e sem erros do axe', async () => {
    const { container } = renderPage(clientFor('run-eng-17', { configured: true }));

    await userEvent.type(await screen.findByPlaceholderText(/descrever impacto/i), 'frete');
    await expectNoA11yViolations(container);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Ver o que será enviado' }));
    const drawer = await screen.findByRole('dialog', { name: 'O que será enviado' });
    expect(await within(drawer).findByRole('region', { name: 'Contexto do pedido' })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Fechar a prévia' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('pede pasta quando ainda não há projeto autorizado', async () => {
    const client = clientFor('run-x');
    render(
      <AppProviders>
        <ProjectSelectionProvider picker={{ pick: vi.fn().mockResolvedValue(null) }}>
          <MemoryRouter initialEntries={['/pedido']}>
            <EngineeringRequestPage client={client} />
          </MemoryRouter>
        </ProjectSelectionProvider>
      </AppProviders>
    );

    expect(await screen.findByRole('heading', { name: 'Pedido de engenharia' })).toBeInTheDocument();
    expect(screen.getByText('Engenharia')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Abrir um projeto' })).toBeInTheDocument();
    expect(client.calls).toHaveLength(0);
  });
});
