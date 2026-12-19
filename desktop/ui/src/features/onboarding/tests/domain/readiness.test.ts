import type { HubEntry } from '@/features/connections-hub';
import type { AiTool } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { readinessChecks, stillChecking, type ReadinessInput } from '../../domain/readiness';

const entry = (id: string, kind: HubEntry['kind'], provider: string, health: HubEntry['health']): HubEntry => ({
  id,
  kind,
  provider,
  name: id,
  detail: '',
  health,
  statusLabel: health,
  tone: 'neutral',
  checkedAt: null,
  failure: null,
  projects: null,
  manageTo: '/conexoes',
  recheck: null
});

const READY: ReadinessInput = {
  hosted: true,
  engine: 'ready',
  profiles: ['management'],
  modelConfigured: true,
  agents: [],
  connections: [entry('Jira', 'service', 'jira', 'ok'), entry('GitHub', 'service', 'github', 'available')],
  timedOut: false
};

const byId = (input: ReadinessInput) => Object.fromEntries(readinessChecks(input).map((check) => [check.id, check]));

describe('primeira abertura · preparação do ambiente', () => {
  it('com o motor pronto, diz o que está pronto e o que fica para depois, sem bloquear', () => {
    const checks = byId(READY);
    expect(checks.engine).toMatchObject({ state: 'done' });
    expect(checks.model).toMatchObject({ state: 'done' });
    expect(checks.connections).toMatchObject({
      state: 'pending',
      text: 'Prontas: Jira. Para configurar quando precisar: GitHub.'
    });
    expect(stillChecking(readinessChecks(READY))).toBe(false);
  });

  it('enquanto o motor sobe, modelo e conexões esperam por ele', () => {
    const checks = readinessChecks({ ...READY, engine: 'starting', modelConfigured: null, connections: null });
    expect(checks.map((check) => check.state)).toEqual(['checking', 'checking', 'checking']);
    expect(stillChecking(checks)).toBe(true);
  });

  it('passado o tempo de espera, quem não respondeu vira "sem leitura"', () => {
    const checks = readinessChecks({ ...READY, engine: 'starting', timedOut: true });
    expect(checks.every((check) => check.state === 'unknown')).toBe(true);
    expect(stillChecking(checks)).toBe(false);
  });

  it('com o motor caído, não espera o que depende dele', () => {
    const checks = byId({ ...READY, engine: 'crashed', modelConfigured: null, connections: null });
    expect(checks.engine).toMatchObject({ state: 'pending' });
    expect(checks.model).toMatchObject({ state: 'unknown', text: 'Depende do motor, que não respondeu.' });
    expect(checks.connections).toMatchObject({ state: 'unknown' });
  });

  it('fora do aplicativo desktop não finge que conferiu', () => {
    const checks = readinessChecks({ ...READY, hosted: false, engine: 'unknown' });
    expect(checks.every((check) => check.state === 'unknown')).toBe(true);
  });

  it('sem chave nem agente, a IA fica para configurar depois', () => {
    expect(byId({ ...READY, modelConfigured: false, agents: [] }).model).toMatchObject({ state: 'pending' });
    const agent = { name: 'Claude Code', installed: true, harnessSupport: true } as AiTool;
    expect(byId({ ...READY, modelConfigured: false, agents: [agent] }).model).toMatchObject({ state: 'done' });
  });

  it('as conexões seguem os perfis escolhidos, sem repetir a linha do modelo de IA', () => {
    const connections = [
      entry('AWS', 'cloud', 'aws', 'ok'),
      entry('Jira', 'service', 'jira', 'ok'),
      entry('OpenAI', 'model', 'openai', 'available')
    ];
    expect(byId({ ...READY, profiles: ['management'], connections }).connections).toMatchObject({
      state: 'done',
      text: 'Prontas: Jira.'
    });
    expect(byId({ ...READY, profiles: ['engineering'], connections }).connections?.text).toBe('Prontas: AWS, Jira.');
  });

  it('lista no máximo três nomes e resume o resto', () => {
    const connections = ['A', 'B', 'C', 'D', 'E'].map((name) => entry(name, 'cloud', name, 'available'));
    expect(byId({ ...READY, profiles: ['engineering'], connections }).connections?.text).toBe(
      'Para configurar quando precisar: A, B, C e mais 2.'
    );
  });
});
