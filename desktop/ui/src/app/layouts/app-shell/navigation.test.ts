import { describe, expect, it } from 'vitest';

import { executionPath, paths } from '@/shared/routing';

import { areaDestination, areaOf, AREAS, describeReviewCount, describeRunActivity } from './navigation';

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
    [paths.projectHarness, 'engineering'],
    [paths.projectArchitecture, 'engineering'],
    [paths.projectDatabase, 'engineering'],
    [paths.configure, 'engineering'],
    [paths.agents, 'connections'],
    [paths.idea, 'engineering'],
    [paths.portfolio, 'management'],
    [paths.management, 'management'],
    [paths.assistant, 'management'],
    [paths.runs, 'activity'],
    [paths.review, 'activity'],
    [paths.usage, 'activity'],
    [paths.audit, 'activity'],
    [executionPath('run-000000000000'), 'activity'],
    [paths.connections, 'connections'],
    [paths.integrations, 'connections'],
    [paths.cloud, 'connections'],
    [paths.connectionsModels, 'connections'],
    [paths.settings, 'settings'],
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

  it('sem projeto aberto a Gestão abre no Portfólio; com projeto, no Andamento', () => {
    const management = AREAS.find((area) => area.id === 'management')!;

    expect(areaDestination(management, false)).toBe(paths.portfolio);
    expect(areaDestination(management, true)).toBe(paths.management);
  });

  it('nenhuma tela repete o id de outra: a busca usa o id como chave', () => {
    const ids = AREAS.flatMap((area) => area.items.flatMap((item) => [item.id, ...(item.tabs ?? []).map((t) => t.id)]));

    expect(new Set(ids).size).toBe(ids.length);
  });
});

describe('aviso do que espera revisão', () => {
  it('mostra o número em tom de atenção, com o nome acessível por extenso, e some sem nada', () => {
    expect(describeReviewCount(0)).toBeUndefined();
    expect(describeReviewCount(1)).toEqual({ text: '1', label: '1 execução espera você', tone: 'warning' });
    expect(describeReviewCount(4)).toEqual({ text: '4', label: '4 execuções esperam você', tone: 'warning' });
  });

  it('a Central fica na área Histórico, logo depois das Execuções', () => {
    const ids = AREAS.find((area) => area.id === 'activity')!.items.map((item) => item.id);

    expect(ids.slice(0, 2)).toEqual(['runs', 'review']);
  });

  it('o uso de modelos fica na área Histórico, depois de "Para revisar" e sem contador', () => {
    const items = AREAS.find((area) => area.id === 'activity')!.items;

    expect(items.map((item) => item.id).slice(1, 3)).toEqual(['review', 'usage']);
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
