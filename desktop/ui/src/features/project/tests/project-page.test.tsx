import harnessFixture from '@contracts/fixtures/engineering/harness.json';
import knowledgeExternalFixture from '@contracts/fixtures/engineering/knowledge-external.json';
import knowledgeFixture from '@contracts/fixtures/engineering/knowledge.json';
import knowledgeMapFixture from '@contracts/fixtures/engineering/knowledge-map.json';
import revisionsFixture from '@contracts/fixtures/engineering/revisions.json';
import profileFixture from '@contracts/fixtures/engineering/profile.json';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { HarnessPage } from '../harness-page';
import { KnowledgePage } from '../knowledge-page';
import { ProjectPage } from '../project-page';
import { ProjectSelectionProvider } from '@/features/project-selection';
import { expectNoA11yViolations } from '@/test/a11y';

const project = { projectId: 'p-aaaaaaaaaaaa', displayName: 'Loja', displayPath: '~\\Loja' };

const item = (name: string, managed = true) => ({ name, path: `.claude/${name}`, managed, issue: null });

const discovery = {
  projectId: project.projectId,
  projectName: 'Loja',
  stacks: [{ id: 'dotnet', name: '.NET', root: '.', version: '10.0', confidence: 'high', evidence: [], notes: [] }],
  tooling: [{ kind: 'test', name: 'dotnet test', command: 'dotnet test', evidence: [] }],
  aiEnvironments: [],
  inventory: { agents: [item('revisor', false)], skills: [], hooks: [], rules: [], mcpServers: [], evals: [] },
  specification: {
    state: 'not_installed',
    version: null,
    lockedHash: null,
    computedHash: null,
    versionTested: false,
    problems: []
  },
  git: { isRepository: true, hasUncommittedChanges: false, changedPaths: [] },
  tools: { git: null, node: null, python: null, pythonCommand: null },
  hasDeclaredConfig: false,
  declaredAiEnvironments: [],
  warnings: [],
  naming: {
    declaration: 'spock.yaml',
    lock: 'spock.lock',
    stateDirectory: '.spock',
    proposal: '.spock/proposal.json',
    proposalSchema: '.spock/schemas/harness-proposal.v1.schema.json',
    harnessEngineer: 'spock-harness-engineer',
    harnessEngineerAgent: '.claude/agents/spock-harness-engineer.md'
  }
};

/** O perfil salvo começa vazio quando `saved` é falso: a tela precisa pedir ao motor que crie o primeiro. */
function clientWith(
  runs: unknown[],
  saved = true,
  knowledge: unknown = knowledgeFixture,
  compatibility: unknown = null,
  profile: unknown = profileFixture.profile
): EngineClient {
  let stored: unknown = saved ? profile : null;
  const refreshed = {
    ...profileFixture.profile,
    analyzedAt: '2026-11-12T12:00:00+00:00',
    history: [
      { at: '2026-11-12T12:00:00+00:00', kind: 'changed', subject: 'Next.js', from: '16.0.1', to: '16.1.0' },
      ...profileFixture.profile.history
    ]
  };
  return {
    request: vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
      if (method === 'harness.runs') return schema.parse({ runs });
      if (method === 'engineering.profile') return schema.parse({ profile: stored, compatibility });
      if (method === 'engineering.knowledge') return schema.parse(knowledge);
      if (method === 'engineering.knowledge.map') return schema.parse(knowledgeMapFixture);
      if (method === 'engineering.knowledge.refresh') return schema.parse(knowledgeFixture.lastRefresh);
      if (method === 'engineering.knowledge.refresh.status')
        return schema.parse({ projectId: project.projectId, progress: null, last: knowledgeFixture.lastRefresh });
      if (method === 'engineering.harness') return schema.parse(harnessFixture);
      if (method === 'engineering.revisions') return schema.parse(revisionsFixture);
      if (method === 'permission.rule.list') return schema.parse({ rules: [] });
      if (method === 'engineering.analyze') {
        stored = stored === null ? profileFixture.profile : refreshed;
        return schema.parse({ profile: stored });
      }
      return schema.parse(discovery);
    }),
    onEvent: vi.fn()
  } as unknown as EngineClient;
}

function LocationProbe() {
  const location = useLocation();
  return <output aria-label="rota">{`${location.pathname} ${JSON.stringify(location.state)}`}</output>;
}

const renderPage = (
  client: EngineClient,
  selected: typeof project | null = project,
  Screen: typeof ProjectPage = ProjectPage
) =>
  render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <Screen client={client} project={selected} />
          <LocationProbe />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );

async function openProfileDetails(profile: HTMLElement) {
  const open = await within(profile).findByRole('button', { name: 'Ver detalhes do perfil' });
  await userEvent.click(open);
  return screen.findByRole('dialog');
}

describe('Projeto · visão geral', () => {
  it('mostra o inventário, a stack e as execuções reais do projeto', async () => {
    const client = clientWith([
      {
        runId: 'run-aaaaaaaaaaaa',
        kind: 'apply',
        state: 'completed',
        startedAt: '2026-11-04T10:00:00Z',
        changesApplied: true,
        reverted: false
      }
    ]);
    renderPage(client);

    expect(await screen.findByText('revisor')).toBeTruthy();
    expect(screen.getByText(/não gerenciado/)).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Configuração aplicada' })).toHaveAttribute(
      'href',
      '/execucao/run-aaaaaaaaaaaa'
    );
    expect(screen.getByText(/alterações aplicadas/)).toBeTruthy();
    expect(client.request).toHaveBeenCalledWith('harness.runs', { projectId: project.projectId }, expect.anything());
    expect(await screen.findByRole('heading', { name: 'Aprovações automáticas' })).toBeTruthy();
    expect(client.request).toHaveBeenCalledWith(
      'permission.rule.list',
      { projectId: project.projectId },
      expect.anything()
    );

    const profile = (await screen.findByRole('heading', { name: 'Perfil tecnológico' })).closest('section')!;
    expect(await within(profile).findByRole('list', { name: 'Tecnologias em destaque' })).toHaveTextContent('Next.js');
    const detail = await openProfileDetails(profile);
    const technologies = within(detail).getByRole('list', { name: 'Tecnologias' });
    expect(technologies).toHaveTextContent('Next.js');
    expect(technologies).toHaveTextContent('Framework web');
    expect(within(detail).getByRole('list', { name: 'Ferramentas' })).toHaveTextContent('pnpm --dir web run test');
    expect(within(detail).getByText(/Regra da stack JavaScript e TypeScript/)).toBeTruthy();
    expect(within(detail).getByText(/Nenhuma ferramenta externa vinculada/)).toBeTruthy();
  });

  it('mostra a situação de suporte de cada versão sem propor atualização', async () => {
    const legacy = {
      ...profileFixture.compatibility.modules[1],
      version: 'net6.0',
      name: '.NET',
      status: 'end-of-life',
      statusLabel: 'Legado sem suporte',
      reason: 'Fim do suporte oficial em 2024-11-12.',
      confirmed: true
    };
    renderPage(clientWith([], true, knowledgeFixture, { ...profileFixture.compatibility, modules: [legacy] }));

    const profile = (await screen.findByRole('heading', { name: 'Perfil tecnológico' })).closest('section')!;
    await within(profile).findByRole('list', { name: 'Tecnologias em destaque' });
    const detail = await openProfileDetails(profile);
    const versions = within(detail).getByRole('list', { name: 'Versões e suporte' });
    expect(versions).toHaveTextContent('.NET net6.0');
    expect(versions).toHaveTextContent('Legado sem suporte');
    expect(versions).toHaveTextContent('Fim do suporte oficial em 2024-11-12.');
    expect(within(detail).getByText(/Os agentes trabalham nas versões do projeto/)).toBeTruthy();
  });

  it('o resumo rápido lê o git e a stack em palavras, não só em contagem', async () => {
    renderPage(clientWith([]));

    expect(screen.getByText('Engenharia (Loja)')).toBeVisible();
    const summary = await screen.findByRole('list', { name: 'Resumo rápido' });
    expect(summary).toHaveTextContent('Limpo');
    expect(summary).toHaveTextContent('Stack');
    expect(summary).toHaveTextContent('.NET');
    expect(summary).toHaveTextContent('10.0');
  });

  it('com mais tecnologias que chips, o "+N" é um botão que abre o detalhe do perfil', async () => {
    const technologies = Array.from({ length: 11 }, (_, index) => ({
      ...profileFixture.profile.technologies[0],
      id: `tech-${index}`,
      name: `Tecnologia ${index}`
    }));
    renderPage(clientWith([], true, knowledgeFixture, null, { ...profileFixture.profile, technologies }));

    const profile = (await screen.findByRole('heading', { name: 'Perfil tecnológico' })).closest('section')!;
    const chips = await within(profile).findByRole('list', { name: 'Tecnologias em destaque' });
    expect(within(chips).getAllByRole('listitem')).toHaveLength(9);

    await userEvent.click(within(chips).getByRole('button', { name: /Mais 3 tecnologias/ }));
    expect(await screen.findByRole('dialog')).toBeTruthy();
  });

  it('sem execuções, diz isso em vez de mostrar uma lista vazia', async () => {
    renderPage(clientWith([]));
    expect(await screen.findByText('Nenhuma execução ainda')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Iniciar um pedido' })).toBeTruthy();
  });

  it('erro do motor vira aviso, não tela quebrada', async () => {
    const client = {
      request: vi.fn(async () => Promise.reject(new Error('falhou'))),
      onEvent: vi.fn()
    } as unknown as EngineClient;
    renderPage(client);
    expect((await screen.findByRole('alert')).textContent).toBeTruthy();
  });

  it('sem perfil salvo, pede ao motor que crie o primeiro; atualizar mostra o que mudou', async () => {
    const client = clientWith([], false);
    renderPage(client);

    const profile = (await screen.findByRole('heading', { name: 'Perfil tecnológico' })).closest('section')!;
    expect(await within(profile).findByRole('list', { name: 'Tecnologias em destaque' })).toHaveTextContent('Next.js');
    expect(client.request).toHaveBeenCalledWith(
      'engineering.analyze',
      { projectId: project.projectId },
      expect.anything()
    );

    await userEvent.click(within(profile).getByRole('button', { name: 'Atualizar perfil' }));
    const detail = await openProfileDetails(profile);
    expect(within(detail).getByRole('list', { name: 'Tecnologias' })).toHaveTextContent('Next.js');
    expect(within(detail).getByText('Next.js mudou de 16.0.1 para 16.1.0.')).toBeTruthy();
    expect(within(detail).getByText('Perfil criado com 2 tecnologias.')).toBeTruthy();
  });

  it('não repete o Harness, as revisões nem o conhecimento: cada um tem a sua tela, e a visão geral aponta para elas', async () => {
    renderPage(clientWith([]));

    await screen.findByRole('heading', { name: 'Perfil tecnológico' });
    expect(screen.queryByRole('heading', { name: 'Harness aplicado' })).toBeNull();
    expect(screen.queryByRole('heading', { name: 'Revisões do Harness' })).toBeNull();
    expect(screen.queryByRole('heading', { name: 'Conhecimento do projeto' })).toBeNull();
    expect(screen.getByText('Outras telas do projeto')).toBeInTheDocument();
    const more = screen.getByRole('list', { name: 'Outras telas do projeto' });
    expect(within(more).getByRole('link', { name: 'Regras e assistentes' })).toHaveAttribute(
      'href',
      '/projeto/harness'
    );
    expect(within(more).getByRole('link', { name: 'Conhecimento' })).toHaveAttribute('href', '/projeto/conhecimento');
  });

  it('sem projeto aberto, oferece abrir um', () => {
    renderPage(clientWith([]), null);
    expect(screen.getByText('Engenharia')).toBeVisible();
    expect(screen.getByText(/Nenhum projeto aberto/)).toBeTruthy();
  });
});

describe('Projeto · conhecimento', () => {
  const FILES = 'Arquivos e índice';
  /** Abre a tela, escolhe a área na lista lateral e devolve o painel dela. */
  const openArea = async (client: EngineClient, area = FILES) => {
    renderPage(client, project, KnowledgePage);
    // A tela abre na Visão geral: toda área, a de arquivos também, se escolhe na lista.
    await userEvent.click(await screen.findByRole('button', { name: new RegExp(`^${area}`) }));
    return (await screen.findByRole('heading', { level: 2, name: area })).closest('section')!;
  };

  it('mostra o conhecimento do projeto: o que entra, o que fica de fora e o estado no índice', async () => {
    const knowledge = await openArea(clientWith([]));
    expect(await within(knowledge).findByText(/3 arquivos podem alimentar o contexto dos agentes/)).toBeTruthy();
    expect(
      within(knowledge).getByText(/No índice: 1 indexado, 1 mudou desde a indexação, 1 ainda não indexado\./)
    ).toBeTruthy();
    expect(within(knowledge).getByText('docs/rascunho/')).toBeTruthy();
    const excluded = within(knowledge).getByRole('list', { name: 'Arquivos fora do conhecimento' });
    expect(excluded).toHaveTextContent('Possível segredo no conteúdo');
    expect(excluded).toHaveTextContent('src/Config.cs');

    expect(
      within(knowledge)
        .getByText(/^Arquivos que entram \(/)
        .closest('summary')
    ).toHaveTextContent('3');
    const entering = within(knowledge).getByRole('list', { name: 'Arquivos que entram' });
    expect(within(entering).getByText('src/App.cs').closest('li')).toHaveTextContent('mudou desde a indexação');
  });

  describe('atualização do índice', () => {
    const openSection = (client: EngineClient) => openArea(client);

    it('mostra quando o índice foi conferido e o tamanho dele', async () => {
      const section = await openSection(clientWith([], true, knowledgeFixture));

      expect(
        await within(section).findByText(/Última conferência do índice: .+ 3 documentos em 7 trechos\./)
      ).toBeTruthy();
    });

    it('sem atualização nesta máquina, diz que o índice ainda não foi montado', async () => {
      const section = await openSection(clientWith([], true, { ...knowledgeFixture, lastRefresh: null }));

      expect(await within(section).findByText(/ainda não foi montado nesta máquina/)).toBeTruthy();
    });

    it('avisa quando sobrou fonte mudada fora do índice', async () => {
      const section = await openSection(
        clientWith([], true, {
          ...knowledgeFixture,
          lastRefresh: { ...knowledgeFixture.lastRefresh, outcome: 'partial', pending: 2, truncated: 1 }
        })
      );

      const line = await within(section).findByText(/Última conferência do índice/);
      expect(line).toHaveTextContent('2 fontes mudadas ainda estão fora do índice.');
      expect(line).toHaveTextContent('1 documento perdeu o fim por passar do teto de trechos por arquivo.');
    });

    it('sem arquivo acima do teto de caracteres, não há aviso de corte', async () => {
      const section = await openSection(clientWith([], true, knowledgeFixture));
      await within(section).findByText(/Última conferência do índice/);

      expect(within(section).queryByText(/só o começo/)).toBeNull();
    });

    it('avisa o arquivo que passa do teto de caracteres, com o teto que o motor mandou', async () => {
      const section = await openSection(
        clientWith([], true, {
          ...knowledgeFixture,
          cut: { count: 1, maxChars: 400000, examples: ['docs/manual.md'] }
        })
      );

      expect(
        await within(section).findByText('1 arquivo passa de 400.000 caracteres e só o começo dele está na busca.')
      ).toBeTruthy();
      expect(within(section).getByRole('list', { name: /^Arquivos: 1 arquivo passa de/ })).toHaveTextContent(
        'docs/manual.md'
      );
    });

    it('com mais arquivos cortados que exemplos, diz quantos ficaram sem nome', async () => {
      const section = await openSection(
        clientWith([], true, {
          ...knowledgeFixture,
          cut: { count: 7, maxChars: 250000, examples: ['a.md', 'b.cs', 'c.ts', 'd.json', 'e.py'] }
        })
      );

      expect(
        await within(section).findByText('7 arquivos passam de 250.000 caracteres e só o começo deles está na busca.')
      ).toBeTruthy();
      // A lista traz os cinco que o motor nomeou e diz que são cinco de sete.
      expect(within(section).getByRole('list', { name: /^Arquivos: 7 arquivos passam de/ })).toHaveTextContent('e.py');
      expect(within(section).getByText('5 de 7')).toBeTruthy();
    });

    describe('mapa do projeto', () => {
      const openMap = (client: EngineClient) => openArea(client, 'Mapa do projeto');
      const withMap = (answer: (schema: { parse(value: unknown): unknown }) => unknown) => {
        const client = clientWith([], true, knowledgeFixture);
        const request = vi.mocked(client.request).getMockImplementation()!;
        vi.mocked(client.request).mockImplementation(async (method, params, schema) =>
          method === 'engineering.knowledge.map'
            ? answer(schema as { parse(value: unknown): unknown })
            : request(method, params, schema)
        );
        return client;
      };

      it('mostra os commits lidos, as versões e as âncoras, sem repetir o que os indicadores do Brain já dizem', async () => {
        const block = await openMap(clientWith([], true, knowledgeFixture));

        await within(block).findByText('Commits lidos');
        expect(within(block).getByText('Até o commit 0123456789')).toBeTruthy();
        expect(within(block).getByText('1 execução · 1 revisão')).toBeTruthy();
        expect(within(block).queryByText('Relações entre arquivos')).toBeNull();
        expect(within(block).queryByText(/Última leitura do histórico: /)).toBeNull();
        expect(within(block).queryByText(/O mapa não liga arquivos de go/)).toBeNull();
      });

      it('com a inteligência local desligada, diz que o mapa não foi consultado', async () => {
        const section = await openMap(
          withMap((schema) => schema.parse({ ...knowledgeMapFixture, state: 'unavailable', files: 0 }))
        );

        expect(await within(section).findByText(/o mapa não foi consultado/)).toBeTruthy();
      });

      it('se a leitura do mapa falha, só a área dele diz isso e as outras seguem', async () => {
        const map = await openMap(
          withMap(() => {
            throw new EngineError('AI_RUNTIME_UNAVAILABLE', 'A inteligência local não está disponível nesta máquina.');
          })
        );

        expect(await within(map).findByText('A inteligência local não está disponível nesta máquina.')).toBeTruthy();

        await userEvent.click(screen.getByRole('button', { name: /^Arquivos e índice/ }));
        const files = (await screen.findByRole('heading', { level: 2, name: 'Arquivos e índice' })).closest('section')!;
        expect(await within(files).findByText(/Última conferência do índice/)).toBeTruthy();
      });
    });

    it('"Atualizar agora" pede a atualização, conta o resultado e lê a visão de novo', async () => {
      const client = clientWith([], true, knowledgeFixture);
      const section = await openSection(client);
      await within(section).findByText(/Última conferência do índice/);
      const reads = () => vi.mocked(client.request).mock.calls.filter(([method]) => method === 'engineering.knowledge');
      const before = reads().length;

      await userEvent.click(within(section).getByRole('button', { name: 'Atualizar agora' }));

      expect(await within(section).findByText('Índice atualizado: 2 documentos gravados, 1 removido.')).toBeTruthy();
      expect(client.request).toHaveBeenCalledWith(
        'engineering.knowledge.refresh',
        { projectId: project.projectId },
        expect.anything()
      );
      expect(reads().length).toBe(before + 1);
    });

    it('a falha da atualização aparece com o motivo e a visão continua na tela', async () => {
      const client = clientWith([], true, knowledgeFixture);
      const request = vi.mocked(client.request).getMockImplementation()!;
      vi.mocked(client.request).mockImplementation(async (method, params, schema) => {
        if (method === 'engineering.knowledge.refresh')
          throw new EngineError('AI_RUNTIME_UNAVAILABLE', 'A inteligência local não está disponível nesta máquina.');
        return request(method, params, schema);
      });
      const section = await openSection(client);
      await within(section).findByText(/Última conferência do índice/);

      await userEvent.click(within(section).getByRole('button', { name: 'Atualizar agora' }));

      expect(await within(section).findByText('A inteligência local não está disponível nesta máquina.')).toBeTruthy();
      expect(within(section).getByText(/3 arquivos podem alimentar o contexto dos agentes/)).toBeTruthy();
    });
  });

  describe('atualização do índice em segundo plano', () => {
    const openSection = (client: EngineClient) => openArea(client);
    const progress = (stage: 'reading' | 'writing', sources = 0, written = 0, pending = 0) => ({
      startedAt: '2026-12-04T09:00:00+00:00',
      stage,
      sources,
      written,
      pending
    });
    /** Cada leitura do andamento devolve a próxima resposta da fila; a última se repete. */
    const clientWithProgress = (answers: (ReturnType<typeof progress> | null | Error)[], refresh?: unknown) => {
      const client = clientWith([], true, knowledgeFixture);
      const request = vi.mocked(client.request).getMockImplementation()!;
      let read = 0;
      vi.mocked(client.request).mockImplementation(async (method, params, schema) => {
        if (method === 'engineering.knowledge.refresh' && refresh !== undefined) return schema.parse(refresh);
        if (method !== 'engineering.knowledge.refresh.status') return request(method, params, schema);
        const answer = answers[Math.min(read++, answers.length - 1)]!;
        if (answer instanceof Error) throw answer;
        return schema.parse({ projectId: project.projectId, progress: answer, last: null });
      });
      return client;
    };
    const calls = (client: EngineClient, name: string) =>
      vi.mocked(client.request).mock.calls.filter(([method]) => method === name).length;

    afterEach(() => vi.useRealTimers());

    it('enquanto o motor lê os arquivos, diz isso e segura o botão de atualizar', async () => {
      const section = await openSection(clientWithProgress([progress('reading')]));

      const line = await within(section).findByText(
        'Atualizando o índice em segundo plano: lendo os arquivos do projeto…'
      );
      expect(line).toHaveAttribute('role', 'status');
      expect(within(section).getByRole('button', { name: 'Atualizando o índice…' })).toBeDisabled();
    });

    it('enquanto grava, conta quantas fontes já estão no índice', async () => {
      const section = await openSection(clientWithProgress([progress('writing', 20017, 5321, 14696)]));

      expect(
        await within(section).findByText('Atualizando o índice em segundo plano: 5.321 de 20.017 fontes no índice.')
      ).toHaveAttribute('role', 'status');
    });

    it('consulta de novo a cada intervalo e, quando termina, lê o conhecimento de novo', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true });
      const client = clientWithProgress([progress('writing', 10, 4, 6), null]);
      const section = await openSection(client);
      await within(section).findByText('Atualizando o índice em segundo plano: 4 de 10 fontes no índice.');
      await within(section).findByText(/Última conferência do índice/);
      const reads = calls(client, 'engineering.knowledge');

      await act(async () => {
        await vi.advanceTimersByTimeAsync(2000);
      });

      await waitFor(() => expect(within(section).queryByText(/Atualizando o índice em segundo plano/)).toBeNull());
      expect(calls(client, 'engineering.knowledge.refresh.status')).toBe(2);
      await waitFor(() => expect(calls(client, 'engineering.knowledge')).toBe(reads + 1));
      expect(within(section).getByRole('button', { name: 'Atualizar agora' })).toBeEnabled();

      await act(async () => {
        await vi.advanceTimersByTimeAsync(6000);
      });
      expect(calls(client, 'engineering.knowledge.refresh.status')).toBe(2);
    });

    it('"Atualizar agora" que não termina na espera avisa e passa a acompanhar o andamento', async () => {
      const client = clientWithProgress([null, progress('writing', 20017, 5321, 14696)], {
        ...knowledgeFixture.lastRefresh,
        outcome: 'running',
        sources: 20017,
        updated: 5321,
        pending: 14696
      });
      const section = await openSection(client);
      await within(section).findByText(/Última conferência do índice/);
      expect(within(section).queryByText(/Atualizando o índice em segundo plano/)).toBeNull();

      await userEvent.click(within(section).getByRole('button', { name: 'Atualizar agora' }));

      expect(
        await within(section).findByText(
          'A atualização do índice continua em segundo plano: 5.321 documentos gravados até agora e 14.696 fontes ainda por entrar. O andamento aparece nesta tela.'
        )
      ).toBeTruthy();
      expect(
        await within(section).findByText('Atualizando o índice em segundo plano: 5.321 de 20.017 fontes no índice.')
      ).toBeTruthy();
      expect(within(section).getByRole('button', { name: 'Atualizando o índice…' })).toBeDisabled();
    });

    it('a falha ao ler o andamento não vira erro: a tela segue com o que tem', async () => {
      const client = clientWithProgress([new EngineError('INTERNAL', 'O motor não respondeu.')]);
      const section = await openSection(client);

      expect(await within(section).findByText(/Última conferência do índice/)).toBeTruthy();
      expect(within(section).queryByText('O motor não respondeu.')).toBeNull();
      expect(within(section).queryByText(/Atualizando o índice em segundo plano/)).toBeNull();
      expect(within(section).getByRole('button', { name: 'Atualizar agora' })).toBeEnabled();
      expect(calls(client, 'engineering.knowledge.refresh.status')).toBe(1);
    });
  });

  describe('decisões como memória', () => {
    const AREA = 'Decisões registradas';
    const openSection = (knowledge: unknown) => openArea(clientWith([], true, knowledge), AREA);

    it('sem decisão registrada, diz isso e manda para o Andamento', async () => {
      const section = await openSection(knowledgeFixture);

      expect(await within(section).findByText(/Nenhuma decisão registrada neste projeto/)).toBeTruthy();
      expect(within(section).getByRole('button', { name: 'Ir ao Andamento' })).toBeInTheDocument();
    });

    it('com decisões, conta por estado e explica o que vai e o que nunca vai', async () => {
      const section = await openSection({
        ...knowledgeFixture,
        memory: { documents: 3, indexed: 1, outdated: 1, pending: 1 }
      });

      const metrics = await within(section).findByRole('list', { name: 'Decisões no índice' });
      expect(within(metrics).getByText('Decisões').nextSibling).toHaveTextContent('3');
      expect(within(metrics).getByText('Indexadas').nextSibling).toHaveTextContent('1');
      expect(within(metrics).getByText('Desatualizadas').nextSibling).toHaveTextContent('1');
      expect(within(metrics).getByText('Pendentes').nextSibling).toHaveTextContent('1');
      await userEvent.click(within(section).getByRole('button', { name: 'O que vai de cada decisão e o que não vai' }));
      const detail = await screen.findByRole('dialog');
      expect(within(detail).getByText(/Vão o título, a data, o que foi decidido, o motivo/)).toBeTruthy();
      expect(within(detail).getByText(/Não vão os fatos do dia/)).toBeTruthy();
      expect(within(detail).getByText(/nunca como ordem/)).toBeTruthy();
      expect(within(detail).getByText(/Não há interruptor por decisão/)).toBeTruthy();
    });
  });

  describe('fontes externas', () => {
    const AREA = 'Fontes externas';
    const withExternal = (external: unknown = knowledgeExternalFixture.external) => ({ ...knowledgeFixture, external });
    const openSection = (knowledge: unknown) => openArea(clientWith([], true, knowledge), AREA);

    it('sem ferramenta vinculada, diz que nada entra e manda para as integrações', async () => {
      const section = await openSection(knowledgeFixture);

      expect(await within(section).findByText(/Nenhuma ferramenta vinculada a este projeto/)).toBeTruthy();
      expect(within(section).getByRole('button', { name: 'Vincular em Conexões › Serviços' })).toBeInTheDocument();
      expect(within(section).queryByRole('list', { name: 'Fontes externas' })).toBeNull();
    });

    it('mostra cada fonte, a autorizada com o que entra e a fechada com a garantia de que nada vai', async () => {
      const section = await openSection(withExternal());

      const list = await within(section).findByRole('list', { name: 'Fontes externas' });
      const [authorized, closed] = within(list).getAllByRole('listitem');
      expect(authorized).toHaveTextContent('GitHub acme/app');
      expect(authorized).toHaveTextContent('Autorizada como contexto');
      expect(authorized).toHaveTextContent('1 de 1 item entram no índice');
      expect(authorized).toHaveTextContent('1 ainda não indexado');
      expect(closed).toHaveTextContent('Não autorizada');
      expect(closed).toHaveTextContent('1 item sincronizado, nenhum entra no índice nem vai ao provedor de IA');
      expect(closed).toHaveTextContent('A decisão é do vínculo, em Integrações');
    });

    it('explica o que passa a ser enviado quando uma fonte é autorizada, e o que nunca vai', async () => {
      const section = await openSection(withExternal());

      await userEvent.click(
        await within(section).findByRole('button', {
          name: 'O que passa a ser enviado quando uma fonte é autorizada'
        })
      );

      const detail = await screen.findByRole('dialog');
      expect(within(detail).getByText(/De cada item vão a chave, o título, o tipo, a situação/)).toBeTruthy();
      expect(
        within(detail).getByText(/Não vão os responsáveis, descrições, comentários, endereços nem credenciais/)
      ).toBeTruthy();
      expect(within(detail).getByText(/marcado como fonte externa/)).toBeTruthy();
      expect(within(detail).getByText(/nenhuma instrução o elimina/)).toBeTruthy();
      expect(
        within(detail).getByText(/Retirar a autorização apaga os itens do índice na próxima execução/)
      ).toBeTruthy();
    });

    it('item que ficou de fora é contado e o motivo é dito', async () => {
      const [first, ...rest] = knowledgeExternalFixture.external;
      const section = await openSection(
        withExternal([{ ...first!, items: 4, documents: 2, withheld: 2, indexed: 2, pending: 0 }, ...rest])
      );

      const list = await within(section).findByRole('list', { name: 'Fontes externas' });

      expect(within(list).getAllByRole('listitem')[0]).toHaveTextContent('2 de 4 itens entram no índice');
      expect(within(list).getAllByRole('listitem')[0]).toHaveTextContent(
        '2 ficaram de fora (acima do limite ou com possível segredo no texto)'
      );
    });

    it('a tela traz só contagens e rótulos, nunca o texto de um item', async () => {
      const section = await openSection(withExternal());

      await within(section).findByRole('list', { name: 'Fontes externas' });

      expect(section.textContent).not.toMatch(/Item da fonte/);
    });
  });

  it('sem projeto aberto, oferece abrir um', () => {
    renderPage(clientWith([]), null, KnowledgePage);
    expect(screen.getByText(/Nenhum projeto aberto/)).toBeTruthy();
  });
});

describe('Projeto · Harness', () => {
  it('mostra o Harness aplicado e aponta o componente modificado à mão, com o arquivo', async () => {
    renderPage(clientWith([]), project, HarnessPage);

    const harness = (await screen.findByRole('heading', { name: 'Harness aplicado' })).closest('section')!;
    expect(
      await within(harness).findByText(/12 componentes: 11 íntegros, 1 modificado à mão, 0 ausentes/)
    ).toBeTruthy();
    const list = within(harness).getByRole('list', { name: 'Componentes do Harness' });
    const first = within(list).getAllByRole('listitem')[0]!;
    expect(first).toHaveTextContent('Agente revisor de código');
    expect(first).toHaveTextContent('Modificado à mão');
    expect(first).toHaveTextContent('.claude/agents/spock-code-reviewer.md');
    expect(within(harness).getByText(/Nada é aplicado sem aprovação/)).toBeTruthy();
  });

  it('aponta a regra gerada da pasta Organização cuja referência mudou, com o que mudou', async () => {
    const outdated = {
      ...harnessFixture,
      components: harnessFixture.components.map((component, index) =>
        index === 1 ? { ...component, referenceChanges: ['análise de 2026-10-01 para 2026-11-17'] } : component
      )
    };
    const client = clientWith([]);
    const base = client.request.bind(client);
    const request = vi.fn(async (method: string, params: unknown, schema: { parse(value: unknown): unknown }) =>
      method === 'engineering.harness'
        ? schema.parse(outdated)
        : base(method as never, params as never, schema as never)
    );
    renderPage({ ...client, request } as unknown as EngineClient, project, HarnessPage);

    const list = await screen.findByRole('list', { name: 'Componentes do Harness' });
    const flagged = within(list)
      .getAllByRole('listitem')
      .filter((row) => row.textContent?.includes('Referência desatualizada'));
    expect(flagged).toHaveLength(1);
    expect(flagged[0]).toHaveTextContent('análise de 2026-10-01 para 2026-11-17');
    expect(flagged[0]).toHaveTextContent('Configure o projeto de novo para atualizá-la.');
  });

  it('dispensar um componente abre o Configurar com o pedido, sem mudar nada antes do plano', async () => {
    const client = clientWith([]);
    renderPage(client, project, HarnessPage);

    await userEvent.click(await screen.findByRole('button', { name: 'Dispensar Agente revisor de código' }));

    const route = screen.getByRole('status', { name: 'rota' }).textContent ?? '';
    expect(route.startsWith('/configurar ')).toBe(true);
    expect(JSON.parse(route.slice('/configurar '.length))).toEqual({
      componentRequest: {
        exclude: [{ id: 'mariliz.agent.code-reviewer', label: 'Agente revisor de código' }],
        include: []
      }
    });
    expect(client.request).not.toHaveBeenCalledWith('harness.plan', expect.anything(), expect.anything());
  });

  it('é uma área de trabalho: a lista lateral diz o que o Harness lido pede, e cada área abre o seu painel', async () => {
    const client = clientWith([]);
    renderPage(client, project, HarnessPage);

    expect(screen.getByText(/Inteligência \(Loja\)/)).toBeVisible();
    const nav = await screen.findByRole('navigation', { name: 'Áreas de regras e assistentes' });
    const components = within(nav).getByRole('button', { name: /Componentes aplicados/ });
    expect(await within(nav).findByText('12 componentes · 1 pede atenção')).toBeTruthy();
    expect(components).toHaveAttribute('aria-current', 'true');
    // Só a área escolhida lê o que é dela.
    expect(client.request).not.toHaveBeenCalledWith('harness.runs', expect.anything(), expect.anything());

    await userEvent.click(within(nav).getByRole('button', { name: 'Revisões' }));
    expect(await screen.findByRole('heading', { name: 'Revisões do Harness' })).toBeTruthy();
    expect(screen.queryByRole('heading', { name: 'Harness aplicado' })).toBeNull();
    expect(within(nav).getByRole('button', { name: 'Revisões' })).toHaveAttribute('aria-current', 'true');
    expect(components).not.toHaveAttribute('aria-current');
  });

  it('Configurar fica à mão no cabeçalho: mudar o Harness é pela jornada, nunca pela tela de leitura', async () => {
    renderPage(clientWith([]), project, HarnessPage);

    await userEvent.click(await screen.findByRole('button', { name: 'Configurar' }));

    expect((screen.getByRole('status', { name: 'rota' }).textContent ?? '').startsWith('/configurar')).toBe(true);
  });

  it('lista as revisões do Harness, com a reversão ligada à revisão que ela desfez', async () => {
    renderPage(clientWith([]), project, HarnessPage);
    await userEvent.click(await screen.findByRole('button', { name: 'Revisões' }));

    const list = await screen.findByRole('list', { name: 'Revisões do Harness' });
    const [revert, dispense, first] = within(list)
      .getAllByRole('listitem')
      .filter((item) => item.parentElement === list);
    expect(revert).toHaveTextContent('Revisão 3');
    expect(revert).toHaveTextContent('reversão da revisão 2');
    expect(revert).toHaveTextContent('Agente revisor de código: criou 1 arquivo');
    expect(dispense).toHaveTextContent('Revertida na revisão 3');
    expect(dispense).toHaveTextContent('Agente revisor de código: removeu 1 arquivo');
    expect(first).toHaveTextContent('Revisão 1');
  });

  it('não traz o inventário nem o conhecimento: só o que foi aplicado e como mudou', async () => {
    renderPage(clientWith([]), project, HarnessPage);

    await screen.findByRole('heading', { name: 'Harness aplicado' });
    expect(screen.queryByRole('heading', { name: 'Conhecimento do projeto' })).toBeNull();
    expect(screen.queryByRole('heading', { name: 'O que já existe' })).toBeNull();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(clientWith([]), project, HarnessPage);
    await screen.findByRole('heading', { name: 'Harness aplicado' });
    await screen.findByRole('list', { name: 'Componentes do Harness' });

    await expectNoA11yViolations(container);
  });

  it('sem projeto aberto, oferece abrir um', () => {
    renderPage(clientWith([]), null, HarnessPage);
    expect(screen.getByText('Inteligência')).toBeVisible();
    expect(screen.getByText(/Nenhum projeto aberto/)).toBeTruthy();
  });
});
