import bootAnswered from '@contracts/fixtures/boot/start-answered.json';
import { beforeEach, describe, expect, it } from 'vitest';

import { bootRecordSchema, type BootRecord } from '@/shared/schema';

import {
  AWAITING_TTL_MS,
  awaitingFromRecord,
  loadAwaiting,
  resumesByItself,
  saveAwaiting
} from '../../domain/awaiting';

function record(result: Record<string, unknown>, capabilityId: string | null = 'management.open_items'): BootRecord {
  return bootRecordSchema.parse({
    ...bootAnswered.boot,
    intent: { ...bootAnswered.boot.intent, capabilityId },
    result: { ...bootAnswered.boot.result, ...result }
  });
}

const blockedByIntegration = { outcome: 'needsInput', route: '/integracoes', routeLabel: 'Abrir Serviços' };

describe('awaitingFromRecord', () => {
  it('um pedido barrado por falta de serviço fica esperando, com o texto e a atividade reconhecida', () => {
    const waiting = awaitingFromRecord(record(blockedByIntegration), '  Liste as tarefas  ', 1000);

    expect(waiting).toEqual({
      text: 'Liste as tarefas',
      capabilityId: 'management.open_items',
      bootId: bootAnswered.boot.id,
      blocker: 'integration',
      since: 1000
    });
  });

  it('falta de modelo também espera, pelas duas telas de modelo', () => {
    expect(awaitingFromRecord(record({ outcome: 'needsInput', route: '/configuracoes/ia' }), 'x')?.blocker).toBe(
      'model'
    );
    expect(awaitingFromRecord(record({ outcome: 'needsInput', route: '/conexoes/modelos' }), 'x')?.blocker).toBe(
      'model'
    );
  });

  it.each([
    ['um pedido atendido', { outcome: 'answered', route: null }, 'management.open_items'],
    ['falta de permissão, sem tela de conexão', { outcome: 'needsInput', route: null }, 'management.open_items'],
    ['uma tela que não é de conexão', { outcome: 'needsInput', route: '/projeto' }, 'management.open_items'],
    ['nenhuma atividade reconhecida', blockedByIntegration, null]
  ])('não espera em %s', (_name, result, capabilityId) => {
    expect(awaitingFromRecord(record(result, capabilityId), 'Liste as tarefas')).toBeNull();
  });

  it('não espera sem texto', () => {
    expect(awaitingFromRecord(record(blockedByIntegration), '   ')).toBeNull();
  });
});

describe('a espera guardada', () => {
  beforeEach(() => window.localStorage.clear());

  const request = awaitingFromRecord(record(blockedByIntegration), 'Liste as tarefas', Date.now())!;

  it('volta como estava ao reabrir, por projeto', () => {
    saveAwaiting('p-1', request);

    expect(loadAwaiting('p-1')).toEqual(request);
    expect(loadAwaiting('p-2')).toBeNull();
  });

  it('desistir apaga só a espera deste projeto', () => {
    saveAwaiting('p-1', request);
    saveAwaiting('p-2', request);

    saveAwaiting('p-1', null);

    expect(loadAwaiting('p-1')).toBeNull();
    expect(loadAwaiting('p-2')).toEqual(request);
  });

  it('uma espera velha demais deixa de valer', () => {
    saveAwaiting('p-1', request);

    expect(loadAwaiting('p-1', request.since + AWAITING_TTL_MS + 1)).toBeNull();
  });

  it('ignora um registro estragado em vez de quebrar a tela', () => {
    window.localStorage.setItem('spock.home.awaiting', '{não é json');
    expect(loadAwaiting('p-1')).toBeNull();

    window.localStorage.setItem('spock.home.awaiting', JSON.stringify({ 'p-1': { text: 1 } }));
    expect(loadAwaiting('p-1')).toBeNull();
  });
});

describe('resumesByItself', () => {
  it('só a espera desta sessão do aplicativo retoma sozinha', () => {
    const base = { text: 'x', capabilityId: 'c', bootId: 'b', blocker: 'integration' as const };

    expect(resumesByItself({ ...base, since: Date.now() + 1000 })).toBe(true);
    expect(resumesByItself({ ...base, since: Date.now() - 24 * 60 * 60 * 1000 })).toBe(false);
  });
});
