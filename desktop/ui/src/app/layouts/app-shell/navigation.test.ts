import { describe, expect, it } from 'vitest';

import { cyclePath, executionPath, paths } from '@/shared/routing';

import {
  areaNotices,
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
    [paths.project, 'projects'],
    [paths.projectHarness, 'projects'],
    [paths.projectCatalog, 'projects'],
    [paths.projectArchitecture, 'projects'],
    [paths.projectDatabase, 'projects'],
    [paths.configure, 'projects'],
    [paths.projectKnowledge, 'projects'],
    [paths.security, 'quality'],
    [paths.quality, 'quality'],
    [paths.qualityAssessments, 'quality'],
    [paths.infrastructure, 'projects'],
    [paths.agents, 'intelligence'],
    [paths.agentsIde, 'intelligence'],
    [paths.idea, 'projects'],
    [paths.audit, 'projects'],
    [paths.timeline, 'projects'],
    [paths.engineeringRequest, 'projects'],
    [paths.cycle, 'projects'],
    [cyclePath('ABC-123'), 'projects'],
    [paths.runs, 'projects'],
    [paths.routines, 'intelligence'],
    [paths.review, 'quality'],
    [executionPath('run-000000000000'), 'projects'],
    [paths.portfolio, 'projects'],
    [paths.management, 'projects'],
    [paths.assistant, 'projects'],
    [paths.report, 'projects'],
    [paths.usage, 'intelligence'],
    [paths.connections, 'connections'],
    [paths.integrations, 'connections'],
    [paths.cloud, 'connections'],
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

  it('a sidebar tem Home, Inteligência, Projetos, Qualidade e Conexões, com Configurações no pé', () => {
    expect(AREAS.map((area) => area.id)).toEqual([
      'home',
      'intelligence',
      'projects',
      'quality',
      'connections',
      'settings'
    ]);
    expect(AREAS.map((area) => area.label)).toEqual([
      'Home',
      'Inteligência',
      'Projetos',
      'Qualidade',
      'Conexões',
      'Configurações'
    ]);
  });

  it('são seis áreas, e cada uma lista as suas telas nesta ordem', () => {
    expect(Object.fromEntries(AREAS.map((area) => [area.id, area.items.map((item) => item.id)]))).toEqual({
      home: [],
      intelligence: ['models', 'agents', 'routines', 'usage'],
      projects: [
        'project',
        'architecture',
        'knowledge',
        'database',
        'harness',
        'cycle',
        'runs',
        'infrastructure',
        'history',
        'portfolio',
        'management',
        'assistant',
        'report'
      ],
      quality: ['review', 'quality', 'assessments', 'security'],
      connections: ['connections-hub', 'integrations', 'cloud'],
      settings: [
        'settings-general',
        'settings-language',
        'settings-notifications',
        'settings-updates',
        'settings-diagnostics',
        'settings-about'
      ]
    });
  });

  it('toda rota que tinha área antes da reorganização continua com uma', () => {
    const owned = [
      ...Object.values(paths).filter((pathname) => pathname !== paths.onboarding),
      executionPath('run-000000000000'),
      cyclePath('ABC-123')
    ];

    for (const pathname of owned) expect(areaOf(pathname), pathname).not.toBeNull();
    // A configuração guiada nunca foi de área nenhuma: ocupa a janela inteira, fora do menu.
    expect(areaOf(paths.onboarding)).toBeNull();
  });

  it('o pedido de engenharia saiu da lista do menu, mas a rota dele segue em Projetos', () => {
    const destinations = AREAS.flatMap((area) => area.items.map((item) => item.to));

    expect(AREAS.flatMap((area) => area.items.map((item) => item.id))).not.toContain('requests');
    expect(destinations).not.toContain(paths.engineeringRequest);
    expect(areaOf(paths.engineeringRequest)?.id).toBe('projects');
  });

  it('só Projetos e Qualidade são do projeto aberto: as demais áreas valem para o computador inteiro', () => {
    expect(AREAS.filter((area) => area.projectScoped).map((area) => area.id)).toEqual(['projects', 'quality']);
  });

  it('para quem é de Gestão, Projetos abre no Portfólio, que funciona sem projeto aberto', () => {
    const projects = navigationFor(['management']).work.find((area) => area.id === 'projects')!;

    expect(projects.to).toBe(paths.portfolio);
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

  it('Banco de dados e Regras e assistentes são telas de Projetos, e não mais de Conexões e Inteligência', () => {
    const projects = AREAS.find((area) => area.id === 'projects')!;
    const harness = projects.items.find((item) => item.id === 'harness')!;

    expect(projects.items.find((item) => item.id === 'database')).toMatchObject({
      to: paths.projectDatabase,
      needsProject: true
    });
    expect(harness).toMatchObject({ to: paths.projectHarness, needsProject: true });
    expect(harness.tabs?.map((tab) => tab.id)).toEqual(['harness-state', 'configure', 'catalog']);
    for (const id of ['connections', 'intelligence']) {
      const area = AREAS.find((entry) => entry.id === id)!;
      expect(area.items.map((item) => item.id)).not.toContain('database');
      expect(area.items.map((item) => item.id)).not.toContain('harness');
    }
  });

  it('Projetos se divide em grupos contínuos: Entender o código, Preparar a IA, Entregar, Operar e Gestão', () => {
    const projects = AREAS.find((area) => area.id === 'projects')!;
    const groups = projects.items.map((item) => [item.group, item.id]);

    expect(groups).toEqual([
      ['Entender o código', 'project'],
      ['Entender o código', 'architecture'],
      ['Entender o código', 'knowledge'],
      ['Entender o código', 'database'],
      ['Preparar a IA', 'harness'],
      ['Entregar', 'cycle'],
      ['Entregar', 'runs'],
      ['Operar e acompanhar', 'infrastructure'],
      ['Operar e acompanhar', 'history'],
      ['Gestão', 'portfolio'],
      ['Gestão', 'management'],
      ['Gestão', 'assistant'],
      ['Gestão', 'report']
    ]);
  });

  it('Inteligência guarda só o que não depende do projeto aberto, e Conexões só serviços e nuvem', () => {
    const items = (id: string) => AREAS.find((area) => area.id === id)!.items.map((item) => item.id);

    expect(items('intelligence')).toEqual(['models', 'agents', 'routines', 'usage']);
    expect(items('connections')).toEqual(['connections-hub', 'integrations', 'cloud']);
    expect(AREAS.find((area) => area.id === 'intelligence')!.items.find((item) => item.id === 'agents')!.tabs).toEqual([
      expect.objectContaining({ label: 'Pedir', to: paths.agents }),
      expect.objectContaining({ label: 'Usar na IDE', to: paths.agentsIde })
    ]);
  });

  it('Banco de dados e Regras e assistentes exigem projeto aberto, e nenhuma tela de Inteligência ou Conexões o exige', () => {
    const needing = AREAS.flatMap((area) =>
      area.items.filter((item) => item.needsProject).map((item) => [area.id, item.id])
    );

    expect(needing.filter(([area]) => area === 'intelligence' || area === 'connections')).toEqual([]);
    expect(needing.map(([, item]) => item)).toEqual(
      expect.arrayContaining(['database', 'harness', 'architecture', 'knowledge'])
    );
  });
});

describe('aviso do que espera revisão', () => {
  it('mostra o número em tom de atenção, com o nome acessível por extenso, e some sem nada', () => {
    expect(describeReviewCount(0)).toBeUndefined();
    expect(describeReviewCount(1)).toEqual({ text: '1', label: '1 execução espera você', tone: 'warning' });
    expect(describeReviewCount(4)).toEqual({ text: '4', label: '4 execuções esperam você', tone: 'warning' });
  });

  it('a decisão humana abre a lista da Qualidade, e as Execuções ficam em Projetos, junto do ciclo', () => {
    const quality = AREAS.find((area) => area.id === 'quality')!;
    const projects = AREAS.find((area) => area.id === 'projects')!.items.map((item) => item.id);

    expect(quality.items[0]).toMatchObject({ id: 'review', to: paths.review });
    expect(projects.indexOf('runs')).toBe(projects.indexOf('cycle') + 1);
    // Quem é de Engenharia não vê as Avaliações, em que a Qualidade abre: para esse perfil ela abre na decisão humana.
    expect(navigationFor(['engineering']).work.find((area) => area.id === 'quality')!.to).toBe(paths.review);
  });

  it('o ciclo fica em Projetos, junto do código', () => {
    const projects = AREAS.find((area) => area.id === 'projects')!;

    expect(projects.items.slice(0, 6).map((item) => item.id)).toEqual([
      'project',
      'architecture',
      'knowledge',
      'database',
      'harness',
      'cycle'
    ]);
    expect(projects.to).toBe(paths.project);
  });

  it('o uso de modelos fica em Inteligência, à vista de todo perfil e sem contador', () => {
    const items = AREAS.find((area) => area.id === 'intelligence')!.items;
    const usage = items.find((item) => item.id === 'usage')!;
    expect(usage).toMatchObject({ label: 'Uso de modelos', to: paths.usage });
    expect(usage).not.toHaveProperty('activity');
    expect(usage).not.toHaveProperty('profiles');
  });
});

describe('aviso da área', () => {
  const runs = { text: '2', label: '2 em andamento', tone: 'info' } as const;
  const review = { text: '1', label: '1 execução espera você', tone: 'warning' } as const;
  const hub = { text: '3', label: '3 conexões precisam de atenção', tone: 'warning' } as const;
  const badges = { runs, review, 'connections-hub': hub };

  it('cada aviso fica na área que tem o item dele: execuções em Projetos, revisão em Qualidade, conexões em Conexões', () => {
    expect(areaNotices(WORK_AREAS, badges)).toEqual({ projects: runs, quality: review, connections: hub });
  });

  it('sem nada a avisar, nenhuma área leva aviso', () => {
    expect(areaNotices(WORK_AREAS, { runs: undefined, review: undefined, 'connections-hub': undefined })).toEqual({});
  });

  it('a área não avisa o que o perfil não acha dentro dela', () => {
    expect(areaNotices(navigationFor(['management']).work, badges)).toEqual({ connections: hub });
    expect(areaNotices(navigationFor(['quality']).work, badges)).toEqual({
      projects: runs,
      quality: review,
      connections: hub
    });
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

  it('modelos e conexões ficam à mão de qualquer perfil; agentes, Regras, Banco de dados e Conhecimento, da Engenharia', () => {
    expect(itemIds(['management'], 'intelligence')).toEqual(['models', 'usage']);
    expect(itemIds(['management'], 'connections')).toEqual(['connections-hub', 'integrations', 'cloud']);
    expect(itemIds(['engineering'], 'intelligence')).toContain('agents');
    expect(itemIds(['engineering'], 'projects')).toEqual(expect.arrayContaining(['knowledge', 'database', 'harness']));
    for (const profile of [['management'], ['quality']] as const) {
      expect(itemIds(profile, 'projects')).not.toContain('database');
      expect(itemIds(profile, 'projects')).not.toContain('harness');
    }
  });

  it('cada perfil vê as telas que já via antes da reorganização, e o uso de modelos passa a ser de todos', () => {
    const shown = (profile: Parameters<typeof navigationFor>[0][number]) =>
      Object.fromEntries(
        navigationFor([profile])
          .work.filter((area) => area.id !== 'home')
          .map((area) => [area.id, area.items.map((item) => item.id)])
      );

    expect(shown('engineering')).toEqual({
      intelligence: ['models', 'agents', 'routines', 'usage'],
      projects: [
        'project',
        'architecture',
        'knowledge',
        'database',
        'harness',
        'cycle',
        'runs',
        'infrastructure',
        'history'
      ],
      quality: ['review', 'quality', 'security'],
      connections: ['connections-hub', 'integrations', 'cloud']
    });
    expect(shown('quality')).toEqual({
      intelligence: ['models', 'routines', 'usage'],
      projects: ['runs'],
      quality: ['review', 'quality', 'assessments'],
      connections: ['connections-hub', 'integrations', 'cloud']
    });
    expect(shown('management')).toEqual({
      intelligence: ['models', 'usage'],
      projects: ['portfolio', 'management', 'assistant', 'report'],
      connections: ['connections-hub', 'integrations', 'cloud']
    });
  });

  it('a área abre numa tela que o perfil vê: a de partida, ou a primeira que ficou no menu dele', () => {
    const to = (profiles: Parameters<typeof navigationFor>[0], area: string) =>
      navigationFor(profiles).work.find((entry) => entry.id === area)?.to;

    expect(to(['engineering', 'quality', 'management'], 'projects')).toBe(paths.project);
    expect(to(['engineering', 'management'], 'projects')).toBe(paths.project);
    expect(to(['quality'], 'projects')).toBe(paths.runs);
    expect(to(['quality'], 'quality')).toBe(paths.qualityAssessments);
    for (const profile of ['engineering', 'quality', 'management'] as const) {
      for (const area of navigationFor([profile]).work.filter((entry) => entry.id !== 'home')) {
        expect(
          area.items.map((item) => item.to),
          `${profile}: ${area.id}`
        ).toContain(area.to);
      }
    }
  });

  it('uma área fora dos perfis, aberta por um link, aparece inteira no painel', () => {
    const management = navigationFor(['management']);
    const quality = WORK_AREAS.find((area) => area.id === 'quality')!;
    expect(management.shown(quality)).toBe(quality);
  });
});
