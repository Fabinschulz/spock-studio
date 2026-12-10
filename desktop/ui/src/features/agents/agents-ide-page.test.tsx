import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { diagnosticsFixture } from '@/test/ide-diagnostics-fixture';

import { AgentsIdePage } from './agents-ide-page';
import { scopedServerName } from './domain/ide-setup';
import { ProjectSelectionProvider } from '@/features/project-selection';

const loja = { projectId: 'p-1', displayName: 'Loja', displayPath: '~\\Loja' };

const ENGINE = 'C:\\Program Files\\Spock\\mariliz-runtime.exe';

const IDE = {
  command: ENGINE,
  args: ['mcp'],
  projectArgument: '--project',
  launcher: null as string | null,
  tools: [{ name: 'project_briefing', title: 'Resumo do projeto', description: 'Tecnologias, comandos e decisões.' }]
};

type SetupReply = { outcome: string; message: string; location?: string | null };

function fakeEngine(
  options: {
    ide?: Omit<typeof IDE, 'projectArgument'> | { command: null };
    setup?: SetupReply | Error;
  } = {}
) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      if (method === 'ide.configure' && options.setup instanceof Error) throw options.setup;
      const reply: Record<string, unknown> = {
        'ide.connection': { ...IDE, ...options.ide },
        'ide.diagnostics': { diagnostics: diagnosticsFixture() },
        'ide.configure': {
          setup: {
            ide: (params as { ide: string }).ide,
            location: null,
            ...(options.setup ?? { outcome: 'configured', message: 'Pronto: o servidor foi registrado.' })
          }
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

function renderPage(client: EngineClient, project: typeof loja | null = loja) {
  return render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter initialEntries={['/agentes/ide']}>
          <AgentsIdePage client={client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

describe('Agentes de IA · Usar na IDE', () => {
  it('mostra como ligar o Spock em cada ferramenta e copia o passo', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.assign(navigator, { clipboard: { writeText } });
    const { container } = renderPage(fakeEngine().client);

    const section = await screen.findByRole('region', { name: 'O Spock dentro da sua ferramenta' });
    const snippet = await within(section).findByLabelText('Configuração para Claude Code');
    expect(snippet).toHaveTextContent(
      `claude mcp add --scope user ${scopedServerName(loja)} -- "${ENGINE}" mcp --project ${loja.projectId}`
    );
    // O catálogo das ferramentas é longo: fica num painel lateral, aberto pelo botão.
    expect(within(section).queryByText('Resumo do projeto')).not.toBeInTheDocument();
    await userEvent.click(within(section).getByRole('button', { name: 'Ver as ferramentas e o que cada uma faz' }));
    const drawer = await screen.findByRole('dialog', { name: 'Ferramentas que a IDE passa a enxergar' });
    expect(within(drawer).getByText('Resumo do projeto')).toBeInTheDocument();
    await userEvent.click(within(drawer).getByRole('button', { name: 'Fechar o detalhe' }));

    await userEvent.click(await within(section).findByRole('button', { name: /^Cursor/ }));
    const cursor = within(section).getByLabelText('Configuração para Cursor');
    expect(JSON.parse(cursor.textContent ?? '')).toEqual({
      mcpServers: { [scopedServerName(loja)]: { command: ENGINE, args: ['mcp', '--project', loja.projectId] } }
    });

    await userEvent.click(within(section).getByRole('button', { name: 'Copiar' }));
    expect(writeText).toHaveBeenCalledWith(cursor.textContent);
    expect(within(section).getByRole('button', { name: 'Copiado' })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  describe('configuração automática', () => {
    async function openSection() {
      return screen.findByRole('region', { name: 'O Spock dentro da sua ferramenta' });
    }

    it('pede ao motor que configure a ferramenta escolhida e mantém o passo manual ao lado', async () => {
      const engine = fakeEngine();
      const { container } = renderPage(engine.client);
      const section = await openSection();
      await within(section).findByLabelText('Configuração para Claude Code');

      // O que o clique vai mudar na máquina é dito antes dele.
      expect(within(section).getByText(/O Spock roda claude mcp add no seu usuário/)).toBeInTheDocument();
      await userEvent.click(within(section).getByRole('button', { name: 'Configurar automaticamente' }));

      expect(engine.calls.find((call) => call.method === 'ide.configure')?.params).toEqual({
        ide: 'claude-code',
        projectId: loja.projectId,
        serverName: scopedServerName(loja)
      });
      expect(await within(section).findByText('Configurado no Claude Code')).toBeInTheDocument();
      expect(within(section).getByText('Pronto: o servidor foi registrado.')).toBeInTheDocument();
      // O manual continua disponível, igual ao de antes.
      expect(within(section).getByLabelText('Configuração para Claude Code')).toBeInTheDocument();
      expect(within(section).getByRole('button', { name: 'Copiar' })).toBeInTheDocument();
      await expectNoA11yViolations(container);
    });

    it('envia a ferramenta que está selecionada', async () => {
      const engine = fakeEngine();
      renderPage(engine.client);
      const section = await openSection();

      await userEvent.click(await within(section).findByRole('button', { name: /^Cursor/ }));
      await userEvent.click(within(section).getByRole('button', { name: 'Configurar automaticamente' }));

      await within(section).findByText('Configurado no Cursor');
      expect(engine.calls.find((call) => call.method === 'ide.configure')?.params).toMatchObject({ ide: 'cursor' });
    });

    it('ferramenta não encontrada vira aviso e manda para o passo manual, sem parecer sucesso', async () => {
      renderPage(
        fakeEngine({
          setup: { outcome: 'tool-missing', message: 'O comando claude não foi encontrado. Use o passo manual abaixo.' }
        }).client
      );
      const section = await openSection();

      await userEvent.click(await within(section).findByRole('button', { name: 'Configurar automaticamente' }));

      expect(await within(section).findByText('Claude Code não encontrado')).toBeInTheDocument();
      expect(within(section).queryByText('Configurado no Claude Code')).not.toBeInTheDocument();
      expect(within(section).getByText(/Use o passo manual abaixo/)).toBeInTheDocument();
    });

    it('já configurado diz que nada mudou', async () => {
      renderPage(fakeEngine({ setup: { outcome: 'unchanged', message: 'Já estava igual ao desta tela.' } }).client);
      const section = await openSection();

      await userEvent.click(await within(section).findByRole('button', { name: 'Configurar automaticamente' }));

      expect(await within(section).findByText('Já estava configurado')).toBeInTheDocument();
    });

    it('erro do motor aparece na tela e o botão volta a poder ser usado', async () => {
      renderPage(fakeEngine({ setup: new Error('motor indisponível') }).client);
      const section = await openSection();

      await userEvent.click(await within(section).findByRole('button', { name: 'Configurar automaticamente' }));

      expect(await within(section).findByText('Não foi possível configurar')).toBeInTheDocument();
      expect(within(section).getByRole('button', { name: 'Configurar automaticamente' })).toBeEnabled();
    });

    it('o resultado de uma ferramenta não aparece em outra', async () => {
      renderPage(fakeEngine().client);
      const section = await openSection();

      await userEvent.click(await within(section).findByRole('button', { name: 'Configurar automaticamente' }));
      await within(section).findByText('Configurado no Claude Code');
      await userEvent.click(within(section).getByRole('button', { name: /^Codex CLI/ }));

      expect(within(section).queryByText('Configurado no Claude Code')).not.toBeInTheDocument();
      expect(within(section).queryByText(/Configurado no Codex/)).not.toBeInTheDocument();
    });
  });

  // C2 (DD-6): com o lançador instalado, o passo chama "spock", sem o caminho do motor nesta máquina.
  it('com o lançador instalado, o passo usa o comando spock e lembra do .mcp.json do Harness', async () => {
    renderPage(fakeEngine({ ide: { ...IDE, launcher: 'spock' } }).client);

    const section = await screen.findByRole('region', { name: 'O Spock dentro da sua ferramenta' });
    const snippet = await within(section).findByLabelText('Configuração para Claude Code');
    expect(snippet).toHaveTextContent(
      `claude mcp add --scope user ${scopedServerName(loja)} -- "spock" mcp --project ${loja.projectId}`
    );
    expect(snippet).not.toHaveTextContent(ENGINE);
    expect(within(section).getByText(/o .mcp.json dele já liga o servidor/)).toBeInTheDocument();
    expect(within(section).queryByText('Comando spock não encontrado')).not.toBeInTheDocument();
  });

  it('sem o lançador, o passo usa o caminho do motor e avisa', async () => {
    renderPage(fakeEngine().client);

    const section = await screen.findByRole('region', { name: 'O Spock dentro da sua ferramenta' });
    await within(section).findByLabelText('Configuração para Claude Code');
    expect(within(section).getByText('Comando spock não encontrado')).toBeInTheDocument();
    expect(within(section).queryByText(/o .mcp.json dele já liga o servidor/)).not.toBeInTheDocument();
  });

  // Validação real M3 e H0-1 (16/11): a conexão lê só o projeto aberto, e não existe mais a opção de ler todos.
  it('com projeto aberto, a configuração lê só ele, sem opção de todos', async () => {
    renderPage(fakeEngine().client);

    const section = await screen.findByRole('region', { name: 'O Spock dentro da sua ferramenta' });
    await within(section).findByLabelText('Configuração para Claude Code');
    expect(within(section).queryByRole('group', { name: 'O que ela pode ler' })).not.toBeInTheDocument();
    expect(within(section).queryByText(/Todos os projetos/)).not.toBeInTheDocument();
    expect(within(section).getByText(new RegExp(`que só\\s+enxergam ${loja.displayName}`))).toBeInTheDocument();
  });

  it('traz o diagnóstico por IDE na própria página, com o projeto aberto, e pede para abrir um sem projeto', async () => {
    const engine = fakeEngine();
    const { unmount } = renderPage(engine.client);

    await userEvent.click(screen.getByRole('button', { name: 'Diagnosticar' }));
    const section = await screen.findByRole('region', { name: 'Diagnóstico por IDE' });
    expect(await within(section).findByRole('heading', { name: 'Cursor' })).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'ide.diagnostics')?.params).toEqual({ projectId: 'p-1' });
    unmount();

    const semProjeto = fakeEngine();
    renderPage(semProjeto.client, null);
    await userEvent.click(screen.getByRole('button', { name: 'Diagnosticar' }));
    const empty = await screen.findByRole('region', { name: 'Diagnóstico por IDE' });
    expect(within(empty).getByText('Abra um projeto para ver o diagnóstico')).toBeInTheDocument();
    expect(semProjeto.calls.some((call) => call.method === 'ide.diagnostics')).toBe(false);
  });

  it('o nome do servidor restrito sai do nome do projeto, sem acento nem espaço', () => {
    expect(scopedServerName({ projectId: 'p-aaaaaaaaaaaa', displayName: 'Gestão de Loja' })).toBe(
      'spock-gestao-de-loja'
    );
    expect(scopedServerName({ projectId: 'p-aaaaaaaaaaaa', displayName: '***' })).toBe('spock-p-aaaaaaaaaaaa');
  });

  // H0-1 (16/11): sem projeto, o comando sairia sem --project, e o servidor não sobe assim.
  it('sem projeto aberto, pede para abrir um em vez de mostrar um comando que não sobe', async () => {
    renderPage(fakeEngine().client, null);

    expect(await screen.findByText('Abra um projeto para ligar a sua ferramenta')).toBeInTheDocument();
    expect(screen.queryByLabelText(/Configuração para/)).not.toBeInTheDocument();
  });

  it('sem saber onde o motor está, não inventa um caminho', async () => {
    renderPage(fakeEngine({ ide: { command: null } }).client);

    expect(await screen.findByText(/não conseguiu descobrir onde está instalado/)).toBeInTheDocument();
    expect(screen.queryByLabelText(/Configuração para/)).not.toBeInTheDocument();
  });
});
