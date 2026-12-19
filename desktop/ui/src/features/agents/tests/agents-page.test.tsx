import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { RunEvent } from '@/shared/schema';
import { handoffState } from '@/shared/routing';
import { expectNoA11yViolations } from '@/test/a11y';
import { diagnosticsFixture } from '@/test/ide-diagnostics-fixture';

import { AgentsPage } from '../agents-page';
import { ProjectSelectionProvider } from '@/features/project-selection';

const loja = { projectId: 'p-1', displayName: 'Loja', displayPath: '~\\Loja' };

const TOOLS = [
  { id: 'claude-code', name: 'Claude Code', binary: 'claude', installed: true, version: '2.1.0', harnessSupport: true },
  { id: 'codex', name: 'Codex CLI', binary: 'codex', installed: false, version: null, harnessSupport: false }
];

const IDE = {
  command: 'C:\\Program Files\\Spock\\mariliz-runtime.exe',
  args: ['mcp'],
  projectArgument: '--project',
  launcher: null as string | null,
  tools: [{ name: 'project_briefing', title: 'Resumo do projeto', description: 'Tecnologias, comandos e decisões.' }]
};

/** Um motor que inicia a execução e deixa o teste emitir as linhas e o fim, na ordem do motor real. */
function fakeEngine(
  // Lido a cada pedido: o teste pode "instalar" uma ferramenta trocando `tools` depois de montar a tela.
  options: {
    tools?: typeof TOOLS;
    error?: string | null;
  } = {}
) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  let emit: (event: RunEvent) => void = () => undefined;
  let finished = false;
  let seq = 1;
  const snapshot = () => ({
    runId: 'run-1',
    projectId: 'p-1',
    kind: 'agent',
    state: finished ? (options.error ? 'failed' : 'completed') : 'running',
    lastSeq: finished ? seq : 1,
    events: [{ seq: 1, type: 'run.state', data: { state: 'running' } }],
    result: finished
      ? {
          kind: 'agent',
          tool: 'claude-code',
          toolName: 'Claude Code',
          exitCode: options.error ? 1 : 0,
          error: options.error ?? null,
          answer: options.error ? '' : 'É uma loja virtual em .NET.'
        }
      : null
  });

  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      const reply: Record<string, unknown> = {
        'aitool.list': { tools: options.tools ?? TOOLS },
        'agent.run': { runId: 'run-1' },
        'run.snapshot': snapshot(),
        'run.cancel': { cancelled: true },
        'ide.connection': IDE,
        'ide.diagnostics': { diagnostics: diagnosticsFixture() }
      };
      return schema.parse(reply[method]);
    },
    async onEvent(handler) {
      emit = handler;
      return () => undefined;
    }
  };
  const send = (type: string, data: Record<string, unknown>) =>
    act(() => emit({ v: 1, kind: 'event', runId: 'run-1', type, seq: ++seq, data } as RunEvent));
  return {
    client,
    calls,
    line: (text: string) => send('agent.output', { line: text }),
    complete: () => {
      finished = true;
      return send('run.completed', { state: options.error ? 'failed' : 'completed' });
    }
  };
}

function renderPage(client: EngineClient, project: typeof loja | null = loja, handoff?: string) {
  const entry = handoff ? { pathname: '/agentes', state: handoffState(handoff) } : '/agentes';
  return render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter initialEntries={[entry]}>
          <AgentsPage client={client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

async function ask(text = 'O que este projeto faz?') {
  const group = await screen.findByRole('group', { name: 'Ferramenta' });
  await userEvent.click(await within(group).findByRole('radio', { name: /Claude Code/ }));
  await userEvent.type(screen.getByLabelText(/O que você quer saber/), text);
  await userEvent.click(screen.getByRole('button', { name: 'Pedir ao agente' }));
}

describe('Agentes de IA · Pedir', () => {
  it('só deixa escolher o que está instalado e diz por que o resto não está', async () => {
    const { container } = renderPage(fakeEngine().client);

    expect(await screen.findByRole('radio', { name: /Claude Code.*Instalada.*versão 2\.1\.0/ })).toBeEnabled();
    expect(
      screen.getByRole('radio', { name: /Codex CLI.*Não encontrada.*comando codex não encontrado neste computador/ })
    ).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Pedir ao agente' })).toBeDisabled();
    expect(screen.getByText('Escolha uma ferramenta instalada e escreva o pedido para enviar.')).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('a ferramenta escolhida fica marcada, e o que falta para enviar vai mudando conforme a pessoa avança', async () => {
    renderPage(fakeEngine().client);

    const claude = await screen.findByRole('radio', { name: /Claude Code/ });
    await userEvent.click(claude);
    expect(claude).toBeChecked();
    expect(screen.getByText('Escreva o pedido para enviar.')).toBeInTheDocument();

    await userEvent.type(screen.getByLabelText(/O que você quer saber/), 'Oi');
    expect(screen.getByText('Pronto: o pedido vai para Claude Code. Ctrl+Enter também envia.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Pedir ao agente' })).toBeEnabled();
  });

  it('o contador mostra quantos caracteres cabem e avisa perto do limite', async () => {
    renderPage(fakeEngine().client);

    const field = await screen.findByLabelText(/O que você quer saber/);
    expect(screen.getByText('0 / 8.000')).toBeInTheDocument();
    expect(field).toHaveAttribute('maxlength', '8000');

    await userEvent.type(field, 'Como funciona?');
    expect(screen.getByText('14 / 8.000')).toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();

    fireEvent.change(field, { target: { value: 'a'.repeat(7300) } });
    expect(screen.getByRole('status')).toHaveTextContent('7.300 / 8.000');
  });

  it('Ctrl+Enter envia o pedido, desde que haja ferramenta e texto', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    const field = await screen.findByLabelText(/O que você quer saber/);
    await userEvent.type(field, 'Sem ferramenta{Control>}{Enter}{/Control}');
    expect(engine.calls.some((call) => call.method === 'agent.run')).toBe(false);

    await userEvent.click(await screen.findByRole('radio', { name: /Claude Code/ }));
    await userEvent.type(field, '{Control>}{Enter}{/Control}');

    expect(await screen.findByText('A ferramenta está escrevendo…')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'agent.run')?.params).toEqual({
      projectId: 'p-1',
      tool: 'claude-code',
      prompt: 'Sem ferramenta'
    });
  });

  it('quem chega pela entrada de pedidos encontra a pergunta preenchida, e nada é enviado sem o clique', async () => {
    const engine = fakeEngine();
    renderPage(engine.client, loja, 'Como funciona a autenticação?');

    expect(await screen.findByLabelText(/O que você quer saber/)).toHaveValue('Como funciona a autenticação?');
    expect(screen.getByRole('button', { name: 'Pedir ao agente' })).toBeDisabled();
  });

  it('pede pelo projeto aberto, mostra a saída ao vivo e depois a resposta', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await ask();
    expect(await screen.findByText('A ferramenta está escrevendo…')).toBeInTheDocument();
    engine.line('Lendo o projeto…');
    expect(screen.getByText('Lendo o projeto…')).toBeInTheDocument();

    engine.complete();

    expect(await screen.findByText('É uma loja virtual em .NET.')).toBeInTheDocument();
    expect(screen.getByText('Concluído')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'agent.run')?.params).toEqual({
      projectId: 'p-1',
      tool: 'claude-code',
      prompt: 'O que este projeto faz?'
    });
    expect(screen.getByRole('link', { name: 'Execuções' })).toHaveAttribute('href', '/execucoes');
  });

  it('quando a ferramenta falha, explica em português e mostra o que ela escreveu', async () => {
    const engine = fakeEngine({ error: 'AGENT_FAILED' });
    renderPage(engine.client);

    await ask();
    engine.line('Error: not logged in');
    engine.complete();

    const notice = await screen.findByText(/A ferramenta terminou com erro/);
    expect(notice).toHaveTextContent('muitas vezes é falta de login');
    expect(screen.getByText('Error: not logged in')).toBeInTheDocument();
  });

  it('enquanto roda, dá para cancelar', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await ask();
    await userEvent.click(await screen.findByRole('button', { name: 'Cancelar' }));

    expect(engine.calls.some((call) => call.method === 'run.cancel' && call.params.runId === 'run-1')).toBe(true);
  });

  it('sem ferramenta instalada, o vazio explica o que houve, lista as compatíveis e mostra a saída', async () => {
    const { container } = renderPage(
      fakeEngine({ tools: TOOLS.map((tool) => ({ ...tool, installed: false })) }).client
    );

    expect(await screen.findByText('Nenhuma ferramenta de IA foi encontrada')).toBeInTheDocument();
    expect(screen.getByText(/não achou nenhum/)).toBeInTheDocument();
    expect(screen.getByText(/Faça o login nela/)).toBeInTheDocument();
    expect(within(screen.getByRole('list', { name: 'Ferramentas compatíveis' })).getAllByRole('listitem')).toHaveLength(
      2
    );
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Pedir ao agente' })).toBeDisabled();
    // Um no texto do cabeçalho e outro no vazio, como saída para quem prefere a IDE.
    const links = screen.getAllByRole('link', { name: 'Usar na IDE' });
    expect(links).toHaveLength(2);
    links.forEach((link) => expect(link).toHaveAttribute('href', '/agentes/ide'));
    await expectNoA11yViolations(container);
  });

  it('depois de instalar a ferramenta, "Procurar de novo" a encontra sem sair da tela', async () => {
    const options = { tools: TOOLS.map((tool) => ({ ...tool, installed: false })) };
    const engine = fakeEngine(options);
    renderPage(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: 'Procurar de novo' }));
    expect(await screen.findByText('Nenhuma ferramenta de IA foi encontrada')).toBeInTheDocument();

    options.tools = TOOLS;
    await userEvent.click(screen.getByRole('button', { name: 'Procurar de novo' }));

    expect(await screen.findByRole('radio', { name: /Claude Code/ })).toBeEnabled();
    expect(screen.queryByText('Nenhuma ferramenta de IA foi encontrada')).not.toBeInTheDocument();
    expect(engine.calls.filter((call) => call.method === 'aitool.list')).toHaveLength(3);
  });

  it('com ferramentas instaladas, "Procurar de novo" também relê a lista sem sair da tela', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await screen.findByRole('radio', { name: /Claude Code/ });
    await userEvent.click(screen.getByRole('button', { name: 'Procurar de novo' }));

    await waitFor(() => expect(engine.calls.filter((call) => call.method === 'aitool.list')).toHaveLength(2));
    expect(screen.getByRole('radio', { name: /Claude Code/ })).toBeEnabled();
  });

  it('sem projeto, aponta para a aba Usar na IDE', () => {
    renderPage(fakeEngine().client, null);

    expect(screen.getByRole('link', { name: 'Usar na IDE' })).toHaveAttribute('href', '/agentes/ide');
    expect(screen.queryByRole('region', { name: 'O Spock dentro da sua ferramenta' })).not.toBeInTheDocument();
  });
});
