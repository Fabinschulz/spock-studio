import { beforeEach, describe, expect, it } from 'vitest';

import { recallRunRequest, rememberRunRequest } from './run-request-memory';

const request = { goal: 'Adicionar timeout no cliente HTTP', impact: true, requiresApproval: false, useModel: false };

describe('memória do pedido', () => {
  beforeEach(() => window.localStorage.clear());

  it('lembra o tipo do item de origem, quando há', () => {
    rememberRunRequest('run-1', { ...request, taskType: 'Bug' });
    expect(recallRunRequest('run-1')?.taskType).toBe('Bug');
    rememberRunRequest('run-2', { ...request, taskType: 'x'.repeat(61) });
    expect(recallRunRequest('run-2')).toBeNull();
  });

  it('lembra o pedido pela execução', () => {
    rememberRunRequest('run-1', request);
    expect(recallRunRequest('run-1')).toEqual(request);
    expect(recallRunRequest('run-2')).toBeNull();
  });

  it('guarda só as últimas 30 execuções', () => {
    for (let index = 0; index < 35; index += 1) rememberRunRequest(`run-${index}`, request);
    expect(recallRunRequest('run-0')).toBeNull();
    expect(recallRunRequest('run-4')).toBeNull();
    expect(recallRunRequest('run-5')).toEqual(request);
    expect(recallRunRequest('run-34')).toEqual(request);
  });

  it('refazer a mesma execução substitui, não duplica', () => {
    rememberRunRequest('run-1', request);
    rememberRunRequest('run-1', { ...request, useModel: true });
    expect(recallRunRequest('run-1')?.useModel).toBe(true);
    expect(JSON.parse(window.localStorage.getItem('spock.run-requests.v1') ?? '[]')).toHaveLength(1);
  });

  it('ignora conteúdo estragado em vez de quebrar a tela', () => {
    window.localStorage.setItem('spock.run-requests.v1', '{não é json');
    expect(recallRunRequest('run-1')).toBeNull();
    window.localStorage.setItem('spock.run-requests.v1', JSON.stringify([{ runId: 'run-1', request: { goal: 3 } }]));
    expect(recallRunRequest('run-1')).toBeNull();
  });

  it('não guarda pedido vazio ou grande demais', () => {
    rememberRunRequest('run-1', { ...request, goal: '' });
    rememberRunRequest('run-2', { ...request, goal: 'x'.repeat(4001) });
    expect(recallRunRequest('run-1')).toBeNull();
    expect(recallRunRequest('run-2')).toBeNull();
  });
});
