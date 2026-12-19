import { describe, expect, it } from 'vitest';

import type { ActivityFeed } from '@/features/runs';

import { navigationFor } from '../navigation';
import { buildCommands, taskCommands } from './commands';

const recent = (id: string, available = true) => ({
  id,
  displayName: `projeto-${id}`,
  displayPath: `~\\${id}`,
  lastOpenedMs: 1,
  available
});

describe('buildCommands', () => {
  it('cada tela do menu vira um comando que leva a ela, com a área como dica e o nome técnico só para a busca', () => {
    const commands = buildCommands([]);

    expect(commands).toContainEqual({
      id: 'screen:harness',
      group: 'Telas',
      label: 'Regras e assistentes',
      hint: 'Projetos',
      description: 'Prepare, confira e amplie as regras, verificações e assistentes de IA do projeto.',
      keywords: 'Harness padrões do projeto engenharia inteligência preparar ia conexões',
      action: { kind: 'go', to: '/projeto/harness' }
    });
    expect(commands.find((command) => command.id === 'screen:settings-diagnostics')?.hint).toBe('Configurações');
    expect(commands.find((command) => command.id === 'screen:models')?.hint).toBe('Inteligência');
    expect(commands.find((command) => command.id === 'screen:runs')?.hint).toBe('Projetos');
    expect(commands.find((command) => command.id === 'screen:review')?.hint).toBe('Qualidade');
    expect(commands.find((command) => command.id === 'screen:database')?.hint).toBe('Projetos');
    expect(commands.find((command) => command.id === 'screen:home')?.hint).toBe('Aplicativo');
  });

  it('todas as áreas aparecem juntas: a paleta leva a qualquer tela, não só às da área aberta', () => {
    const labels = buildCommands([]).map((command) => command.label);

    expect(labels).toEqual(expect.arrayContaining(['Regras e assistentes', 'Portfólio', 'Execuções', 'Serviços']));
  });

  it('as abas e as telas fora do menu também são achadas', () => {
    const byId = new Map(buildCommands([]).map((command) => [command.id, command]));

    expect(byId.get('screen:catalog')?.hint).toBe('Projetos, Regras e assistentes');
    expect(byId.get('screen:architecture')?.action).toEqual({ kind: 'go', to: '/projeto/arquitetura' });
    expect(byId.get('screen:idea')).toMatchObject({ hint: 'Projetos', action: { kind: 'go', to: '/ideia' } });
  });

  it('Banco de dados e Regras e assistentes são achados pelo nome técnico e pelos novos locais, e só por quem os vê no menu', () => {
    const byId = new Map(buildCommands([]).map((command) => [command.id, command]));

    expect(byId.get('screen:database')).toMatchObject({
      hint: 'Projetos',
      action: { kind: 'go', to: '/projeto/banco' }
    });
    expect(byId.get('screen:database')?.keywords).toContain('SQL DBA ER');
    expect(byId.get('screen:harness')).toMatchObject({
      hint: 'Projetos',
      action: { kind: 'go', to: '/projeto/harness' }
    });
    expect(byId.get('screen:harness')?.keywords).toContain('Harness');
    expect(byId.get('screen:configure')?.hint).toBe('Projetos, Regras e assistentes');

    for (const profile of ['management', 'quality'] as const) {
      const ids = buildCommands([], { areas: navigationFor([profile]).work }).map((command) => command.id);
      expect(ids, profile).not.toContain('screen:database');
      expect(ids, profile).not.toContain('screen:harness');
      expect(ids, profile).not.toContain('screen:catalog');
    }
    const engineering = buildCommands([], { areas: navigationFor(['engineering']).work }).map((command) => command.id);
    expect(engineering).toEqual(expect.arrayContaining(['screen:database', 'screen:harness', 'screen:catalog']));
  });

  it('o pedido de engenharia saiu do menu, mas a busca ainda o acha, para quem já o via', () => {
    const requests = (areas?: Parameters<typeof taskCommands>[0]) =>
      buildCommands([], { areas }).find((command) => command.id === 'screen:requests');
    const menu = (...profiles: Parameters<typeof navigationFor>[0]) => navigationFor(profiles).work;

    expect(requests()).toEqual({
      id: 'screen:requests',
      group: 'Telas',
      label: 'Pedidos',
      hint: 'Projetos',
      description: 'Descreva o que quer mudar e veja o impacto antes de mexer em qualquer arquivo.',
      keywords: 'pedido de engenharia workflow trabalho',
      action: { kind: 'go', to: '/pedido' }
    });
    expect(requests(menu('engineering'))).toBeDefined();
    expect(requests(menu('quality'))).toBeUndefined();
    expect(requests(menu('management'))).toBeUndefined();
    expect(taskCommands(menu('management')).map((task) => task.label)).not.toContain('Pedir uma mudança no projeto');
  });

  it('as áreas antigas ainda acham as telas que eram delas', () => {
    const byId = new Map(buildCommands([]).map((command) => [command.id, command]));
    const cases: [string, string[]][] = [
      ['operações', ['review', 'runs', 'routines']],
      ['gestão', ['portfolio', 'management', 'assistant', 'report', 'usage']],
      ['engenharia', ['project', 'architecture', 'database', 'security', 'infrastructure', 'history']],
      ['inteligência', ['knowledge', 'harness', 'connections-hub', 'integrations', 'cloud']],
      ['conexões', ['database']]
    ];

    for (const [old, screens] of cases) {
      for (const id of screens) expect(byId.get(`screen:${id}`)?.keywords, `${old}: ${id}`).toContain(old);
    }
  });

  it('as ações do aplicativo vêm antes das telas', () => {
    const commands = buildCommands([]);

    expect(commands[0]).toMatchObject({ group: 'Ações', action: { kind: 'pick-project' } });
    expect(commands.filter((command) => command.group === 'Ações').map((command) => command.action)).toEqual(
      expect.arrayContaining([
        { kind: 'shell', action: 'activity' },
        { kind: 'shell', action: 'terminal' },
        { kind: 'shell', action: 'shortcuts' }
      ])
    );
  });

  it('projetos recentes viram comandos de abrir, e o caminho só serve à busca', () => {
    const commands = buildCommands([recent('a')]);

    expect(commands.at(-1)).toEqual({
      id: 'project:a',
      group: 'Projetos',
      label: 'projeto-a',
      hint: 'Abrir projeto',
      keywords: '~\\a',
      action: { kind: 'open-project', recentId: 'a' }
    });
  });

  it('um projeto cuja pasta não existe mais não é oferecido', () => {
    expect(buildCommands([recent('a', false)]).some((command) => command.id === 'project:a')).toBe(false);
  });

  describe('execuções', () => {
    const item = (runId: string, state: string) =>
      ({
        runId,
        projectId: 'p-1',
        projectName: 'loja-api',
        kind: 'validate',
        state,
        startedAt: '2026-11-20T10:00:00Z',
        interrupted: false
      }) as ActivityFeed['tasks'][number];

    it('cada tarefa e execução recente vira um comando que abre a execução, a tarefa primeiro', () => {
      const feed: ActivityFeed = {
        tasks: [item('run-t', 'awaiting_approval')],
        recent: [item('run-r', 'completed')]
      };

      const runs = buildCommands([], { feed }).filter((command) => command.group === 'Atividade');

      expect(runs.map((command) => command.id)).toEqual(['run:run-t', 'run:run-r']);
      expect(runs[0]).toMatchObject({
        label: 'Validação · loja-api',
        hint: 'Aguardando aprovação',
        action: { kind: 'go', to: '/execucao/run-t' }
      });
    });

    it('sem texto a lista não se enche: há um teto de tarefas e de execuções recentes', () => {
      const many = (prefix: string, state: string) =>
        Array.from({ length: 12 }, (_, index) => item(`${prefix}-${index}`, state));

      const feed = { tasks: many('t', 'running'), recent: many('r', 'completed') };
      const runs = buildCommands([], { feed }).filter((command) => command.group === 'Atividade');

      expect(runs).toHaveLength(10);
    });

    it('sem a lista do motor, não há grupo de atividade', () => {
      expect(buildCommands([]).some((command) => command.group === 'Atividade')).toBe(false);
    });
  });

  describe('ferramentas de IA', () => {
    const tool = (id: string, name: string, version: string | null) => ({
      id,
      name,
      binary: id,
      installed: true,
      version,
      harnessSupport: true
    });

    it('cada ferramenta instalada vira um comando que leva a Agentes de IA, com a versão como dica', () => {
      const commands = buildCommands([], {
        tools: [tool('claude', 'Claude Code', '2.1.0'), tool('codex', 'Codex', null)]
      });

      expect(commands.filter((command) => command.group === 'Agentes')).toEqual([
        expect.objectContaining({
          id: 'agent:claude',
          label: 'Claude Code',
          hint: 'Instalado, 2.1.0',
          action: { kind: 'go', to: '/agentes' }
        }),
        expect.objectContaining({ id: 'agent:codex', label: 'Codex', hint: 'Instalado' })
      ]);
    });

    it('o executável entra só na busca, para quem o conhece pelo comando', () => {
      const command = buildCommands([], { tools: [tool('claude', 'Claude Code', null)] }).find(
        (entry) => entry.id === 'agent:claude'
      );

      expect(command?.keywords).toContain('claude');
      expect(command?.label).toBe('Claude Code');
    });

    it('sem a lista do motor, não há grupo de agentes', () => {
      expect(buildCommands([]).some((command) => command.group === 'Agentes')).toBe(false);
    });
  });

  it('as telas que tratam de documentos e de assistentes se acham por essas palavras', () => {
    const byId = new Map(buildCommands([]).map((command) => [command.id, command]));

    expect(byId.get('screen:knowledge')?.keywords).toContain('documentos');
    expect(byId.get('screen:idea')?.keywords).toContain('documentos');
    expect(byId.get('screen:catalog')?.keywords).toContain('assistentes');
    expect(byId.get('screen:agents')?.keywords).toContain('assistentes');
  });

  it('nenhum comando repete o id de outro', () => {
    const ids = buildCommands([recent('a')]).map((command) => command.id);

    expect(new Set(ids).size).toBe(ids.length);
  });
});

describe('taskCommands', () => {
  it('cada tarefa do dia a dia leva a uma tela do menu e herda o que ela explica', () => {
    const tasks = taskCommands();
    const screens = new Map(buildCommands([]).map((command) => [JSON.stringify(command.action), command]));

    expect(tasks.map((task) => task.label)).toContain('Pedir uma mudança no projeto');
    for (const task of tasks) {
      expect(task.group).toBe('O que você pode fazer');
      expect(screens.get(JSON.stringify(task.action))?.description).toBe(task.description);
    }
  });
});
