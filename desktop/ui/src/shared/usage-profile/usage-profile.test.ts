import { beforeEach, describe, expect, it } from 'vitest';

import { isConfigured, readUsageProfiles, resetUsageProfiles, saveUsageProfiles } from './profile-store';
import { describeProfiles, orderByProfiles, relevantConnection, USAGE_PROFILES } from './profiles';

const STARTS = [{ id: 'bug' }, { id: 'tasks' }, { id: 'implement' }, { id: 'analyze' }];

beforeEach(() => window.localStorage.clear());

describe('perfis de utilização', () => {
  it('são três, sem um quarto perfil de "ver tudo"', () => {
    expect(USAGE_PROFILES.map((profile) => profile.label)).toEqual(['Engenharia', 'Qualidade', 'Gestão']);
  });

  it('cada perfil só ordena atalhos que existem', () => {
    const ids = STARTS.map((start) => start.id);
    for (const profile of USAGE_PROFILES) expect(ids).toEqual(expect.arrayContaining([...profile.quickStarts]));
  });

  it('um perfil põe os atalhos dele primeiro e mantém todos', () => {
    expect(orderByProfiles(STARTS, ['management']).map((start) => start.id)).toEqual([
      'tasks',
      'analyze',
      'bug',
      'implement'
    ]);
  });

  it('vários perfis combinam a melhor posição de cada atalho, sem repetir', () => {
    const ordered = orderByProfiles(STARTS, ['engineering', 'management']).map((start) => start.id);
    expect(ordered).toEqual(['implement', 'tasks', 'bug', 'analyze']);
    expect(new Set(ordered).size).toBe(STARTS.length);
  });

  it('sem perfil, a ordem é a de sempre', () => {
    expect(orderByProfiles(STARTS, [])).toEqual(STARTS);
  });

  it('a conexão relevante vale pelo tipo ou pelo provedor, em qualquer perfil escolhido', () => {
    expect(relevantConnection(['engineering'], 'cloud', 'aws')).toBe(true);
    expect(relevantConnection(['management'], 'cloud', 'aws')).toBe(false);
    expect(relevantConnection(['management', 'engineering'], 'cloud', 'aws')).toBe(true);
    expect(relevantConnection([], 'service', 'jira')).toBe(false);
  });

  it('descreve a combinação em português', () => {
    expect(describeProfiles(['quality'])).toBe('Qualidade');
    expect(describeProfiles(['management', 'engineering'])).toBe('Engenharia e Gestão');
    expect(describeProfiles(['engineering', 'quality', 'management'])).toBe('Engenharia, Qualidade e Gestão');
  });
});

describe('seleção guardada neste computador', () => {
  it('na primeira abertura não há escolha', () => {
    expect(readUsageProfiles()).toEqual({ profiles: [], configuredAt: null });
    expect(isConfigured(readUsageProfiles())).toBe(false);
  });

  it.each([
    [['engineering']],
    [['quality']],
    [['management']],
    [['engineering', 'quality']],
    [['engineering', 'management']],
    [['quality', 'management']],
    [['engineering', 'quality', 'management']]
  ] as const)('guarda e relê a combinação %j', (profiles) => {
    expect(saveUsageProfiles(profiles, new Date('2026-12-16T10:00:00Z'))).toBe(true);
    expect(readUsageProfiles()).toEqual({ profiles, configuredAt: '2026-12-16T10:00:00.000Z' });
    expect(isConfigured(readUsageProfiles())).toBe(true);
  });

  it('guarda na ordem canônica e sem repetidos', () => {
    saveUsageProfiles(['management', 'engineering', 'management']);
    expect(readUsageProfiles().profiles).toEqual(['engineering', 'management']);
  });

  it('recusa guardar sem nenhum perfil', () => {
    expect(() => saveUsageProfiles([])).toThrow();
  });

  it('redefinir volta à primeira abertura', () => {
    saveUsageProfiles(['quality']);
    resetUsageProfiles();
    expect(isConfigured(readUsageProfiles())).toBe(false);
  });

  it('quem escolheu o perfil antigo não precisa escolher de novo', () => {
    window.localStorage.setItem('spock.onboarding', '{"profile":"architecture","finishedAt":null}');
    expect(readUsageProfiles().profiles).toEqual(['engineering']);
    expect(isConfigured(readUsageProfiles())).toBe(true);

    window.localStorage.setItem('spock.onboarding', '{"profile":"other","finishedAt":"2026-12-01T00:00:00.000Z"}');
    expect(readUsageProfiles().profiles).toEqual(['engineering', 'quality', 'management']);
  });

  it('redefinir depois da migração não traz a escolha antiga de volta', () => {
    window.localStorage.setItem('spock.onboarding', '{"profile":"quality","finishedAt":null}');
    resetUsageProfiles();
    expect(window.localStorage.getItem('spock.onboarding')).toBeNull();
    expect(isConfigured(readUsageProfiles())).toBe(false);
  });

  it('um valor estranho guardado vira "sem escolha", sem quebrar a tela', () => {
    window.localStorage.setItem('spock.usage-profiles', '{"version":2,"profiles":["admin"],"configuredAt":"x"}');
    expect(isConfigured(readUsageProfiles())).toBe(false);
    window.localStorage.setItem('spock.usage-profiles', 'não é json');
    expect(isConfigured(readUsageProfiles())).toBe(false);
  });
});
