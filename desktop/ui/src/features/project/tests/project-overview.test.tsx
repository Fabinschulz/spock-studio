import profileFixture from '@contracts/fixtures/engineering/profile.json';
import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { runsPathForProject } from '@/features/runs';
import { EngineError, type EngineClient } from '@/shared/api';
import { expectNoA11yViolations } from '@/test/a11y';

import { clientWith, discovery, item, project } from './support/project-engine';
import { renderPage } from './support/render-page';

const NOW = '2026-12-19T12:00:00Z';

const run = (runId: string, startedAt: string, state = 'completed', over: Record<string, unknown> = {}) => ({
  runId,
  kind: 'apply',
  state,
  startedAt,
  changesApplied: true,
  reverted: false,
  ...over
});

/** Um projeto em ordem: tudo gerenciado, sem mudança local e com execuções, para nada disputar a atenção. */
const settled = {
  ...discovery,
  inventory: { ...discovery.inventory, agents: [item('revisor', true)] }
};

const route = () => screen.getByRole('status', { name: 'rota' }).textContent ?? '';

async function openTab(name: string) {
  await userEvent.click(await screen.findByRole('tab', { name }));
}

/** O relógio vale só para o `Date`: os temporizadores seguem reais, e a janela de 30 dias fica fixa. */
beforeEach(() => vi.useFakeTimers({ toFake: ['Date'], now: Date.parse(NOW) }));
afterEach(() => vi.useRealTimers());

describe('Projeto · visão geral', () => {
  it('abre na visão geral, com as cinco abas, o próximo passo e os números do projeto', async () => {
    renderPage(clientWith([]));

    const tabs = await screen.findByRole('tablist', { name: 'Seções do projeto' });
    expect(
      within(tabs)
        .getAllByRole('tab')
        .map((tab) => tab.textContent)
    ).toEqual(['Visão geral', 'Capacidades', 'Integrações', 'Execuções', 'Governança']);
    expect(within(tabs).getByRole('tab', { name: 'Visão geral' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByText('Projetos (Loja)')).toBeVisible();
    expect(await screen.findByRole('heading', { name: 'Prepare o projeto para a IA' })).toBeTruthy();

    const summary = screen.getByRole('list', { name: 'Resumo rápido' });
    expect(summary).toHaveTextContent('Capacidades gerenciadas');
    expect(summary).toHaveTextContent('0 de 1');
    expect(summary).toHaveTextContent('1 não gerenciadas');
    expect(summary).toHaveTextContent('Limpo');
    expect(summary).toHaveTextContent('.NET');
    expect(summary).toHaveTextContent('10.0');
    // O inventário e a lista completa de execuções moram nas abas, não na visão geral.
    expect(screen.queryByRole('heading', { name: 'O que já existe no projeto' })).toBeNull();
    expect(screen.queryByText('Outras telas do projeto')).toBeNull();
  });

  it('sem pendência, o próximo passo diz "Nada pendente" e nada pede atenção', async () => {
    renderPage(
      clientWith([run('r1', '2026-12-18T10:00:00Z')], true, undefined, null, undefined, { discovery: settled })
    );

    expect(await screen.findByRole('heading', { name: 'Nada pendente' })).toBeTruthy();
    expect(await screen.findByText('Nada pede atenção')).toBeTruthy();
  });

  it('lista os pontos de atenção com a origem de cada um e leva à aba que resolve', async () => {
    renderPage(clientWith([]));

    const attention = (await screen.findByRole('heading', { name: 'Pontos de atenção' })).closest('section')!;
    const unmanaged = await within(attention).findByTestId('attention-unmanaged');
    expect(unmanaged).toHaveTextContent('1 capacidade não é gerenciada pelo Spock.');
    expect(unmanaged).toHaveTextContent('Origem: Inventário do projeto.');

    await userEvent.click(within(unmanaged).getByRole('button', { name: 'Ver capacidades' }));

    expect(screen.getByRole('tab', { name: 'Capacidades' })).toHaveAttribute('aria-selected', 'true');
    expect(route()).toContain('?aba=capacidades');
  });

  it('mostra no máximo cinco pontos e diz quantos ficaram de fora', async () => {
    const crowded = {
      ...discovery,
      git: { isRepository: true, hasUncommittedChanges: true, changedPaths: ['a'] },
      specification: { ...discovery.specification, state: 'invalid', problems: [] },
      warnings: [1, 2, 3].map((n) => ({ code: `w${n}`, message: `Aviso ${n}.`, paths: [] }))
    };
    renderPage(clientWith([], true, undefined, null, undefined, { discovery: crowded, modelConfigured: false }));

    const attention = (await screen.findByRole('heading', { name: 'Pontos de atenção' })).closest('section')!;
    await within(attention).findByTestId('attention-model-missing');
    expect(within(attention).getAllByTestId(/^attention-/)).toHaveLength(5);
    expect(within(attention).getByText('Mais 2 pontos fora desta lista.')).toBeTruthy();
    expect(within(attention).queryByText('Aviso 3.')).toBeNull();
  });

  it('aponta o modelo de IA que falta, com o caminho para configurá-lo', async () => {
    renderPage(clientWith([], true, undefined, null, undefined, { discovery: settled, modelConfigured: false }));

    const item = await screen.findByTestId('attention-model-missing');
    expect(item).toHaveTextContent('Nenhum modelo de IA está configurado.');
    expect(within(item).getByRole('link', { name: 'Configurar o modelo' })).toHaveAttribute(
      'href',
      '/conexoes/modelos'
    );
  });

  it('versão em fim de suporte vira ponto de atenção e marca o chip da tecnologia', async () => {
    const [typescript, nextjs] = profileFixture.compatibility.modules;
    const legacy = {
      ...nextjs!,
      version: '12.0.0',
      status: 'end-of-life',
      statusLabel: 'Legado sem suporte'
    };
    renderPage(
      clientWith([], true, undefined, { ...profileFixture.compatibility, modules: [typescript!, legacy] }, undefined, {
        discovery: settled
      })
    );

    const item = await screen.findByTestId('attention-end-of-life');
    expect(item).toHaveTextContent('Uma versão está em fim de suporte: Next.js 12.0.0.');
    const chips = await screen.findByRole('list', { name: 'Tecnologias em destaque' });
    expect(chips).toHaveTextContent('Next.js');
    expect(chips).toHaveTextContent('· Legado sem suporte');
  });

  it('os indicadores de capacidades e execuções abrem a aba deles', async () => {
    renderPage(clientWith([run('r1', '2026-12-18T10:00:00Z')]));

    await userEvent.click(
      await screen.findByRole('button', { name: 'Capacidades gerenciadas: 0 de 1. Abrir a aba Capacidades' })
    );
    expect(screen.getByRole('tab', { name: 'Capacidades' })).toHaveAttribute('aria-selected', 'true');

    await openTab('Visão geral');
    expect(route()).not.toContain('aba=');
    await userEvent.click(
      screen.getByRole('button', { name: 'Execuções: 1 nos últimos 30 dias. Abrir a aba Execuções' })
    );
    expect(screen.getByRole('tab', { name: 'Execuções' })).toHaveAttribute('aria-selected', 'true');
    expect(route()).toContain('?aba=execucoes');
  });

  it('as execuções dos últimos 30 dias são contadas por estado; as mais antigas ficam de fora', async () => {
    renderPage(
      clientWith([
        run('r1', '2026-12-18T10:00:00Z'),
        run('r2', '2026-12-10T10:00:00Z'),
        run('r3', '2026-12-01T10:00:00Z', 'failed'),
        run('r4', '2026-09-01T10:00:00Z')
      ])
    );

    const summary = await screen.findByRole('list', { name: 'Resumo rápido' });
    expect(summary).toHaveTextContent('Execuções3');
    expect(summary).toHaveTextContent('Últimos 30 dias · Concluído: 2 · Falhou: 1');
  });

  it('só com execuções antigas, o indicador diz que não houve nenhuma nos 30 dias, sem barra vazia', async () => {
    renderPage(clientWith([run('antiga', '2026-09-01T10:00:00Z')]));

    expect(await screen.findByText('Nenhuma nos últimos 30 dias')).toBeTruthy();
  });

  it('sem execuções, o painel convida ao primeiro pedido', async () => {
    renderPage(clientWith([]));

    expect(await screen.findByText('Nenhuma execução ainda')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Iniciar um pedido' })).toHaveAttribute('href', '/pedido');
  });

  it('as execuções recentes são as cinco mais novas, e "Ver todas" abre a aba Execuções', async () => {
    const runs = Array.from({ length: 7 }, (_, index) => run(`run-${index}`, `2026-12-1${index}T10:00:00Z`));
    renderPage(clientWith(runs));

    const list = await screen.findByRole('list', { name: 'Execuções recentes' });
    const rows = within(list).getAllByRole('listitem');
    expect(rows).toHaveLength(5);
    expect(within(rows[0]!).getByRole('link', { name: 'Configuração aplicada' })).toHaveAttribute(
      'href',
      '/execucao/run-6'
    );
    expect(rows[0]).toHaveTextContent('Concluído');
    expect(rows[0]).toHaveTextContent('Alterações aplicadas');

    await userEvent.click(screen.getByRole('button', { name: 'Ver todas' }));
    expect(screen.getByRole('tab', { name: 'Execuções' })).toHaveAttribute('aria-selected', 'true');
  });

  it('mostra a situação de suporte de cada versão no detalhe do perfil, sem propor atualização', async () => {
    const legacy = {
      ...profileFixture.compatibility.modules[1]!,
      version: 'net6.0',
      name: '.NET',
      status: 'end-of-life',
      statusLabel: 'Legado sem suporte',
      reason: 'Fim do suporte oficial em 2024-11-12.',
      confirmed: true
    };
    renderPage(clientWith([], true, undefined, { ...profileFixture.compatibility, modules: [legacy] }));

    await userEvent.click(await screen.findByRole('button', { name: 'Ver detalhes do perfil' }));

    const detail = await screen.findByRole('dialog');
    const versions = within(detail).getByRole('list', { name: 'Versões e suporte' });
    expect(versions).toHaveTextContent('.NET net6.0');
    expect(versions).toHaveTextContent('Legado sem suporte');
    expect(versions).toHaveTextContent('Fim do suporte oficial em 2024-11-12.');
    expect(within(detail).getByText(/Os agentes trabalham nas versões do projeto/)).toBeTruthy();
    expect(within(detail).getByRole('list', { name: 'Ferramentas' })).toHaveTextContent('pnpm --dir web run test');
    expect(within(detail).getByText(/Nenhuma ferramenta externa vinculada/)).toBeTruthy();
  });

  it('com mais tecnologias que chips, o "+N" é um botão que abre o detalhe do perfil', async () => {
    const technologies = Array.from({ length: 11 }, (_, index) => ({
      ...profileFixture.profile.technologies[0]!,
      id: `tech-${index}`,
      name: `Tecnologia ${index}`
    }));
    renderPage(clientWith([], true, undefined, null, { ...profileFixture.profile, technologies }));

    const chips = await screen.findByRole('list', { name: 'Tecnologias em destaque' });
    expect(within(chips).getAllByRole('listitem')).toHaveLength(9);

    await userEvent.click(within(chips).getByRole('button', { name: /Mais 3 tecnologias/ }));
    expect(await screen.findByRole('dialog')).toBeTruthy();
  });

  it('sem perfil salvo, pede ao motor que crie o primeiro; atualizar mostra o que mudou', async () => {
    const client = clientWith([], false);
    renderPage(client);

    const section = (await screen.findByRole('heading', { name: 'Tecnologias' })).closest('section')!;
    expect(await within(section).findByRole('list', { name: 'Tecnologias em destaque' })).toHaveTextContent('Next.js');
    expect(client.request).toHaveBeenCalledWith(
      'engineering.analyze',
      { projectId: project.projectId },
      expect.anything()
    );

    await userEvent.click(within(section).getByRole('button', { name: 'Atualizar perfil' }));
    await userEvent.click(await within(section).findByRole('button', { name: 'Ver detalhes do perfil' }));
    const detail = await screen.findByRole('dialog');
    expect(within(detail).getByText('Next.js mudou de 16.0.1 para 16.1.0.')).toBeTruthy();
    expect(within(detail).getByText('Perfil criado com 2 tecnologias.')).toBeTruthy();
  });

  it('erro do motor vira aviso, não tela quebrada', async () => {
    const client = {
      request: vi.fn(async () => Promise.reject(new Error('falhou'))),
      onEvent: vi.fn()
    } as unknown as EngineClient;
    renderPage(client);
    expect((await screen.findByRole('alert')).textContent).toBeTruthy();
  });

  it('sem projeto aberto, oferece abrir um', () => {
    renderPage(clientWith([]), null);
    expect(screen.getByText('Projetos')).toBeVisible();
    expect(screen.getByText(/Nenhum projeto aberto/)).toBeTruthy();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(clientWith([run('r1', '2026-12-18T10:00:00Z')]));
    await screen.findByRole('list', { name: 'Execuções recentes' });
    await screen.findByRole('list', { name: 'Tecnologias em destaque' });
    await screen.findByTestId('attention-unmanaged');

    await expectNoA11yViolations(container);
  });
});

describe('Projeto · abas na URL', () => {
  it('trocar de aba escreve a aba no endereço; a visão geral é o endereço sem ela', async () => {
    renderPage(clientWith([]));

    await openTab('Governança');
    expect(route()).toContain('?aba=governanca');
    expect(screen.getByRole('tabpanel')).toHaveAccessibleName('Governança');

    await openTab('Visão geral');
    expect(route()).not.toContain('aba=');
  });

  it('um endereço com a aba abre direto nela', async () => {
    renderPage(clientWith([]), project, undefined, '/?aba=integracoes');

    expect(await screen.findByRole('heading', { name: 'Spock nas ferramentas de IA' })).toBeTruthy();
    expect(screen.getByRole('tab', { name: 'Integrações' })).toHaveAttribute('aria-selected', 'true');
  });

  it('uma aba que não existe cai na visão geral', async () => {
    renderPage(clientWith([]), project, undefined, '/?aba=qualquer');

    expect(await screen.findByRole('tab', { name: 'Visão geral' })).toHaveAttribute('aria-selected', 'true');
  });
});

describe('Projeto · aba Capacidades', () => {
  const inventory = {
    ...discovery,
    inventory: {
      ...discovery.inventory,
      agents: [{ ...item('revisor', false), issue: 'Sem descrição no cabeçalho.' }],
      skills: [item('planejar', true)]
    }
  };

  it('lista os seis tipos item a item, com o estado, o caminho e o problema', async () => {
    renderPage(
      clientWith([], true, undefined, null, undefined, { discovery: inventory }),
      project,
      undefined,
      '/?aba=capacidades'
    );

    const agents = await screen.findByRole('list', { name: 'Agentes: itens' });
    expect(agents).toHaveTextContent('revisor');
    expect(agents).toHaveTextContent('Não gerenciado');
    expect(agents).toHaveTextContent('.claude/revisor');
    expect(agents).toHaveTextContent('Sem descrição no cabeçalho.');
    expect(screen.getByRole('list', { name: 'Skills: itens' })).toHaveTextContent('Gerenciado');
    expect(screen.getByRole('region', { name: 'Hooks' })).toHaveTextContent('Nada neste tipo.');
    expect(screen.getByText(/1 de 2 gerenciadas pelo Spock/)).toBeTruthy();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(
      clientWith([], true, undefined, null, undefined, { discovery: inventory }),
      project,
      undefined,
      '/?aba=capacidades'
    );
    await screen.findByRole('list', { name: 'Agentes: itens' });

    await expectNoA11yViolations(container);
  });
});

describe('Projeto · aba Integrações', () => {
  const connected = {
    ...profileFixture.profile,
    connections: [{ role: 'repository', provider: 'github', resource: 'acme/loja' }]
  };
  const withEnvironments = {
    ...discovery,
    aiEnvironments: [
      { id: 'a', name: 'Ambiente A', supported: true, confidence: 'high', evidence: [] },
      { id: 'b', name: 'Ambiente B', supported: false, confidence: 'low', evidence: [] }
    ],
    declaredAiEnvironments: ['ambiente-a']
  };

  it('mostra cada ferramenta de IA com a última consulta, as ferramentas vinculadas e os ambientes detectados', async () => {
    renderPage(
      clientWith([], true, undefined, null, connected, { discovery: withEnvironments }),
      project,
      undefined,
      '/?aba=integracoes'
    );

    const tools = await screen.findByRole('list', { name: 'Ferramentas de IA' });
    const [first, , last] = within(tools)
      .getAllByRole('listitem')
      .filter((row) => row.parentElement === tools);
    expect(first).toHaveTextContent('Conectada');
    expect(first).toHaveTextContent('Última consulta');
    expect(last).toHaveTextContent('Não configurada');
    expect(last).toHaveTextContent('Nenhuma consulta registrada neste projeto');

    expect(await screen.findByRole('list', { name: 'Ferramentas externas vinculadas' })).toHaveTextContent('acme/loja');
    const environments = screen.getByRole('list', { name: 'Ambientes de IA detectados' });
    expect(environments).toHaveTextContent('Ambiente A');
    expect(environments).toHaveTextContent('Suportado');
    expect(environments).toHaveTextContent('Sem suporte do Spock');
    expect(screen.getByText(/Declarados na configuração do projeto: ambiente-a/)).toBeTruthy();
  });

  it('sem vínculo nem ambiente, diz isso e aponta onde vincular', async () => {
    renderPage(clientWith([]), project, undefined, '/?aba=integracoes');

    expect(await screen.findByText('Nenhuma ferramenta vinculada')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Vincular em Conexões › Serviços' })).toHaveAttribute(
      'href',
      '/integracoes'
    );
    expect(screen.getByText('Nenhum ambiente de IA detectado')).toBeTruthy();
  });

  it('se a leitura das ferramentas de IA falha, só esse bloco diz isso', async () => {
    const client = clientWith([]);
    const base = vi.mocked(client.request).getMockImplementation()!;
    vi.mocked(client.request).mockImplementation(async (method, params, schema) => {
      if (method === 'ide.diagnostics') throw new EngineError('INTERNAL', 'O registro de auditoria não respondeu.');
      return base(method, params, schema);
    });
    renderPage(client, project, undefined, '/?aba=integracoes');

    expect(await screen.findByText('O registro de auditoria não respondeu.')).toBeTruthy();
    expect(screen.getByText('Nenhum ambiente de IA detectado')).toBeTruthy();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(
      clientWith([], true, undefined, null, connected, { discovery: withEnvironments }),
      project,
      undefined,
      '/?aba=integracoes'
    );
    await screen.findByRole('list', { name: 'Ferramentas de IA' });
    await screen.findByRole('list', { name: 'Ferramentas externas vinculadas' });

    await expectNoA11yViolations(container);
  });
});

describe('Projeto · aba Execuções', () => {
  it('lista as execuções do projeto e aponta a Central, já filtrada no projeto', async () => {
    renderPage(
      clientWith([run('r1', '2026-12-18T10:00:00Z', 'failed', { changesApplied: false })]),
      project,
      undefined,
      '/?aba=execucoes'
    );

    const list = await screen.findByRole('list', { name: 'Execuções do projeto' });
    expect(list).toHaveTextContent('Falhou');
    expect(list).toHaveTextContent('Nada alterado');
    expect(screen.getByRole('link', { name: 'Ver todas as execuções' })).toHaveAttribute('href', runsPathForProject());
  });

  it('com mais de vinte, mostra as vinte mais novas e diz quantas existem', async () => {
    const runs = Array.from({ length: 25 }, (_, index) =>
      run(`run-${index}`, new Date(Date.parse(NOW) - index * 3_600_000).toISOString())
    );
    renderPage(clientWith(runs), project, undefined, '/?aba=execucoes');

    const list = await screen.findByRole('list', { name: 'Execuções do projeto' });
    expect(within(list).getAllByRole('listitem')).toHaveLength(20);
    expect(screen.getByText(/As 20 mais recentes de 25/)).toBeTruthy();
  });

  it('sem execuções, convida ao primeiro pedido', async () => {
    renderPage(clientWith([]), project, undefined, '/?aba=execucoes');

    expect(await screen.findByText('Nenhuma execução ainda')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Iniciar um pedido' })).toBeTruthy();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(
      clientWith([run('r1', '2026-12-18T10:00:00Z')]),
      project,
      undefined,
      '/?aba=execucoes'
    );
    await screen.findByRole('list', { name: 'Execuções do projeto' });

    await expectNoA11yViolations(container);
  });
});

describe('Projeto · aba Governança', () => {
  it('mostra o estado da especificação, as aprovações automáticas e o hook de política', async () => {
    const drifted = {
      ...discovery,
      specification: {
        ...discovery.specification,
        state: 'drifted',
        version: '1.2.0',
        versionTested: true,
        problems: ['A regra x mudou no disco.']
      }
    };
    renderPage(
      clientWith([], true, undefined, null, undefined, { discovery: drifted }),
      project,
      undefined,
      '/?aba=governanca'
    );

    const spec = (await screen.findByRole('heading', { name: 'Especificação do Spock' })).closest('section')!;
    expect(spec).toHaveTextContent('Diferente da aplicada');
    expect(within(spec).getByRole('list', { name: 'Dados da especificação' })).toHaveTextContent(
      'Versão 1.2.0, testada com o Spock'
    );
    expect(within(spec).getByRole('list', { name: 'Problemas da especificação' })).toHaveTextContent(
      'A regra x mudou no disco.'
    );
    expect(await screen.findByRole('heading', { name: 'Aprovações automáticas' })).toBeTruthy();
    expect(await screen.findByRole('heading', { name: 'O que o hook de política faz' })).toBeTruthy();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderPage(clientWith([]), project, undefined, '/?aba=governanca');
    await screen.findByText('Nenhuma regra ainda');
    await screen.findByText(/Ver regras e limites/);

    await expectNoA11yViolations(container);
  });
});
