import { beforeEach, describe, expect, it } from 'vitest';

import { finishOnboarding, isFirstRun, readOnboarding, restartOnboarding, setUsageProfile } from './onboarding-store';
import { orderByProfile, relevantConnection, USAGE_PROFILES, usageProfile } from './profiles';

const STARTS = [{ id: 'bug' }, { id: 'tasks' }, { id: 'implement' }, { id: 'analyze' }];

beforeEach(() => window.localStorage.clear());

describe('perfil de uso', () => {
  it('oferece os seis perfis do onboarding, na ordem da especificação', () => {
    expect(USAGE_PROFILES.map((profile) => profile.label)).toEqual([
      'Engenharia de software',
      'Qualidade e testes',
      'Gestão e produto',
      'Arquitetura de software',
      'Infraestrutura e Cloud',
      'Outro perfil'
    ]);
  });

  it('cada perfil só ordena atalhos que existem', () => {
    const ids = STARTS.map((start) => start.id);
    for (const profile of USAGE_PROFILES) expect(ids).toEqual(expect.arrayContaining([...profile.quickStarts]));
  });

  it('o perfil põe os atalhos dele primeiro e mantém todos', () => {
    const ordered = orderByProfile(STARTS, usageProfile('management'));
    expect(ordered.map((start) => start.id)).toEqual(['tasks', 'analyze', 'bug', 'implement']);
  });

  it('sem perfil, ou com Outro perfil, a ordem é a de sempre', () => {
    expect(orderByProfile(STARTS, null)).toEqual(STARTS);
    expect(orderByProfile(STARTS, usageProfile('other'))).toEqual(STARTS);
  });

  it('a conexão relevante vale pelo tipo inteiro ou pelo provedor daquele tipo', () => {
    const infra = usageProfile('infrastructure');
    expect(relevantConnection(infra, 'cloud', 'aws')).toBe(true);
    expect(relevantConnection(infra, 'service', 'github')).toBe(true);
    expect(relevantConnection(infra, 'service', 'jira')).toBe(false);
    expect(relevantConnection(null, 'cloud', 'aws')).toBe(false);
  });
});

describe('estado do onboarding', () => {
  it('é a primeira abertura enquanto nada foi guardado', () => {
    expect(isFirstRun()).toBe(true);
    expect(readOnboarding()).toEqual({ profile: null, finishedAt: null });
  });

  it('escolher o perfil já conta como passagem pelo onboarding, mas não como conclusão', () => {
    expect(setUsageProfile('quality')).toBe(true);
    expect(isFirstRun()).toBe(false);
    expect(readOnboarding()).toEqual({ profile: 'quality', finishedAt: null });
  });

  it('concluir guarda a hora; refazer volta a mostrar sem perder o perfil', () => {
    setUsageProfile('architecture');
    finishOnboarding(new Date('2026-12-16T10:00:00Z'));
    expect(readOnboarding()).toEqual({ profile: 'architecture', finishedAt: '2026-12-16T10:00:00.000Z' });

    restartOnboarding();
    expect(readOnboarding()).toEqual({ profile: 'architecture', finishedAt: null });
  });

  it('um valor estranho guardado vira estado vazio, sem quebrar a tela', () => {
    window.localStorage.setItem('spock.onboarding', '{"profile":"admin","finishedAt":42}');
    expect(readOnboarding()).toEqual({ profile: null, finishedAt: null });
    window.localStorage.setItem('spock.onboarding', 'não é json');
    expect(readOnboarding()).toEqual({ profile: null, finishedAt: null });
  });
});
