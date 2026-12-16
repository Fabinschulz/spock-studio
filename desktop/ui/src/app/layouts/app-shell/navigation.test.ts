import { describe, expect, it } from 'vitest';

import { executionPath, paths } from '@/shared/routing';

import {
  areaOf,
  AREAS,
  describeReviewCount,
  describeRunActivity,
  layoutOf,
  navigationFor,
  WORK_AREAS
} from './navigation';

describe('resumo dos itens do menu', () => {
  const items = AREAS.flatMap((area) => area.items);

  it('todo item diz em poucas palavras para que serve, e o resumo cabe sob o nome', () => {
    for (const item of items) {
      expect(item.summary, item.label).toBeTruthy();
      expect(item.summary!.length, item.label).toBeLessThanOrEqual(40);
    }
  });
});

describe('áreas · a que área uma tela pertence', () => {
  it.each([
    [paths.home, 'home'],
    [paths.project, 'engineering'],
    [paths.projectHarness, 'intelligence'],
    [paths.projectArchitecture, 'engineering'],
    [paths.projectDatabase, 'engineering'],
    [paths.configure, 'intelligence'],
    [paths.projectKnowledge, 'intelligence'],
    [paths.security, 'engineering'],
    [paths.quality, 'quality'],
    [paths.qualityAssessments, 'quality'],
    [paths.infrastructure, 'engineering'],
    [paths.agents, 'intelligence'],
    [paths.agentsIde, 'intelligence'],
    [paths.idea, 'engineering'],
    [paths.audit, 'engineering'],
    [paths.timeline, 'engineering'],
    [paths.engineeringRequest, 'engineering'],
    [paths.runs, 'operations'],
    [paths.routines, 'operations'],
    [paths.review, 'operations'],
    [executionPath('run-000000000000'), 'operations'],
    [paths.portfolio, 'management'],
    [paths.management, 'management'],
    [paths.assistant, 'management'],
    [paths.report, 'management'],
    [paths.usage, 'management'],
    [paths.connections, 'intelligence'],
    [paths.integrations, 'intelligence'],
    [paths.cloud, 'intelligence'],
    [paths.connectionsModels, 'intelligence'],
    [paths.settings, 'settings'],
    [paths.settingsAi, 'settings'],
    [paths.settingsDiagnostics, 'settings']
  ])('%s é da área %s', (pathname, area) => {
    expect(areaOf(pathname)?.id).toBe(area);
  });

  it('não confunde caminhos parecidos: só vale o caminho inteiro ou o que está abaixo dele', () => {
    expect(areaOf('/gestaoextra')).toBeNull();
    expect(areaOf('/projetos')).toBeNull();
  });

  it('cada área leva a uma tela que pertence a ela', () => {
    for (const area of AREAS) expect(areaOf(area.to)?.id).toBe(area.id);
  });

  it('a sidebar tem Home, Inteligência, Engenharia, Qualidade, Operações e Gestão, com Configurações no pé', () => {
    expect(AREAS.map((area) => area.id)).toEqual([
      'home',
      'intelligence',
      'engineering',
      'quality',
      'operations',
      'management',
      'settings'
    ]);
    expect(AREAS.map((area) => area.label)).toEqual([
      'Home',
      'Inteligência',
      'Engenharia',
      'Qualidade',
      'Operações',
      'Gestão',
      'Configurações'
    ]);
  });

  it('só Engenharia e Qualidade são do projeto aberto: as demais áreas valem para o computador inteiro', () => {
    expect(AREAS.filter((area) => area.projectScoped).map((area) => area.id)).toEqual(['engineering', 'quality']);
  });

  it('a Gestão abre no Portfólio, que funciona sem projeto aberto', () => {
    const management = AREAS.find((area) => area.id === 'management')!;

    expect(management.to).toBe(paths.portfolio);
  });

  it('nenhuma tela repete o id de outra: a busca usa o id como chave', () => {
    const ids = AREAS.flatMap((area) => area.items.flatMap((item) => [item.id, ...(item.tabs ?? []).map((t) => t.id)]));

    expect(new Set(ids).size).toBe(ids.length);
  });

  it('Modelos de IA não se repetem em Configurações: ficam só em Inteligência', () => {
    const settings = AREAS.find((area) => area.id === 'settings')!;
    expect(settings.items.map((item) => item.id)).toEqual([
      'settings-general',
      'settings-language',
      'settings-notifications',
      'settings-updates',
      'settings-diagnostics',
      'settings-about'
    ]);
    expect(settings.to).toBe(paths.settingsGeneral);
  });

  it('Configurações se divide em Aplicativo e Suporte, e cada grupo é contínuo', () => {
    const settings = AREAS.find((area) => area.id === 'settings')!;
    const groups = settings.items.map((item) => item.group);

    expect(groups).toEqual(['Aplicativo', 'Aplicativo', 'Aplicativo', 'Aplicativo', 'Suporte', 'Suporte']);
  });

  it('Banco de dados é uma tela da Engenharia, e não mais uma aba de Regras e assistentes', () => {
    const project = AREAS.find((area) => area.id === 'engineering')!;
    const harness = AREAS.find((area) => area.id === 'intelligence')!.items.find((item) => item.id === 'harness')!;

    expect(project.items.find((item) => item.id === 'database')).toMatchObject({
      to: paths.projectDatabase,
      needsProject: true
    });
    expect(harness.tabs?.map((tab) => tab.id)).not.toContain('database');
  });
});

describe('aviso do que espera revisão', () => {
  it('mostra o número em tom de atenção, com o nome acessível por extenso, e some sem nada', () => {
    expect(describeReviewCount(0)).toBeUndefined();
    expect(describeReviewCount(1)).toEqual({ text: '1', label: '1 execução espera você', tone: 'warning' });
    expect(describeReviewCount(4)).toEqual({ text: '4', label: '4 execuções esperam você', tone: 'warning' });
  });

  it('a decisão humana abre Operações, e a Central fica antes das Execuções', () => {
    const operations = AREAS.find((area) => area.id === 'operations')!;

    expect(operations.items.map((item) => item.id)).toEqual(['review', 'runs', 'routines']);
    expect(operations.to).toBe(paths.review);
  });

  it('o pedido e o ciclo ficam na Engenharia, junto do código', () => {
    const engineering = AREAS.find((area) => area.id === 'engineering')!;

    expect(engineering.items.map((item) => item.id)).toEqual([
      'project',
      'architecture',
      'database',
      'requests',
      'cycle',
      'security',
      'infrastructure',
      'history'
    ]);
    expect(engineering.to).toBe(paths.project);
  });

  it('o uso de modelos fica em Gestão, sem contador', () => {
    const items = AREAS.find((area) => area.id === 'management')!.items;
    const usage = items.find((item) => item.id === 'usage')!;
    expect(usage).toMatchObject({ label: 'Uso de modelos', to: paths.usage });
    expect(usage).not.toHaveProperty('activity');
  });
});

describe('aviso de execuções', () => {
  it('prefere a aprovação pendente e some quando não há nada', () => {
    expect(describeRunActivity(null)).toBeUndefined();
    expect(describeRunActivity({ running: 0, awaitingApproval: 0 })).toBeUndefined();
    expect(describeRunActivity({ running: 2, awaitingApproval: 1 })).toEqual({
      text: '1',
      label: '1 aguardando aprovação, 2 em andamento',
      tone: 'warning'
    });
    expect(describeRunActivity({ running: 2, awaitingApproval: 0 })).toEqual({
      text: '2',
      label: '2 em andamento',
      tone: 'info'
    });
  });
});

describe('layout · como a tela ocupa a área de trabalho', () => {
  it('a tela de banco é uma área de trabalho, mesmo estando sob o prefixo do resumo do projeto', () => {
    expect(layoutOf(paths.projectDatabase)).toBe('workspace');
  });

  it('Regras e assistentes e a biblioteca são área de trabalho, e a jornada Configurar, que divide o item, segue como página', () => {
    expect(layoutOf(paths.projectHarness)).toBe('workspace');
    expect(layoutOf(paths.projectCatalog)).toBe('workspace');
    expect(layoutOf(paths.projectArchitecture)).toBe('workspace');
    expect(layoutOf(paths.configure)).toBe('page');
  });

  it('o Andamento é área de trabalho, e o Relatório, que está sob o mesmo prefixo, segue como página', () => {
    expect(layoutOf(paths.management)).toBe('workspace');
    expect(layoutOf(paths.report)).toBe('page');
  });

  it('as demais telas, e as rotas fora do menu, seguem como página', () => {
    expect(layoutOf(paths.project)).toBe('page');
    expect(layoutOf('/rota-que-nao-existe')).toBe('page');
  });
});

describe('menu por perfil', () => {
  const ids = (profiles: Parameters<typeof navigationFor>[0]) => navigationFor(profiles).work.map((area) => area.id);
  const itemIds = (profiles: Parameters<typeof navigationFor>[0], area: string) =>
    navigationFor(profiles)
      .work.find((entry) => entry.id === area)
      ?.items.map((item) => item.id) ?? [];

  it('cada combinação mostra a união das áreas dos perfis, sem repetir', () => {
    const combos = [
      ['engineering'],
      ['quality'],
      ['management'],
      ['engineering', 'quality'],
      ['engineering', 'management'],
      ['quality', 'management'],
      ['engineering', 'quality', 'management']
    ] as const;
    for (const combo of combos) {
      const shown = ids(combo);
      expect(new Set(shown).size).toBe(shown.length);
      const union = new Set(combo.flatMap((profile) => ids([profile])));
      expect(new Set(shown)).toEqual(union);
    }
  });

  it('os três perfis mostram todas as áreas e todas as telas', () => {
    const all = navigationFor(['engineering', 'quality', 'management']);
    expect(all.work.map((area) => area.id)).toEqual(WORK_AREAS.map((area) => area.id));
    for (const area of all.work)
      expect(area.items).toHaveLength(WORK_AREAS.find((entry) => entry.id === area.id)!.items.length);
  });

  it('Início e Configurações são de todos os perfis', () => {
    for (const profile of ['engineering', 'quality', 'management'] as const) {
      expect(ids([profile])[0]).toBe('home');
      expect(navigationFor([profile]).settings.items.length).toBeGreaterThan(0);
    }
  });

  it('modelos e conexões ficam à mão de qualquer perfil; Harness e agentes, da Engenharia', () => {
    expect(itemIds(['management'], 'intelligence')).toEqual(['models', 'connections-hub', 'integrations', 'cloud']);
    expect(itemIds(['engineering'], 'intelligence')).toEqual(
      expect.arrayContaining(['agents', 'harness', 'knowledge'])
    );
  });

  it('uma área fora dos perfis, aberta por um link, aparece inteira no painel', () => {
    const management = navigationFor(['management']);
    const engineering = WORK_AREAS.find((area) => area.id === 'engineering')!;
    expect(management.shown(engineering)).toBe(engineering);
  });
});
