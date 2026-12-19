import { describe, expect, it } from 'vitest';

import type { TimelineEvent, WorkflowSnapshot } from '@/shared/schema';

import {
  alwaysAllowKinds,
  applyLive,
  describeEvent,
  fromSnapshot,
  offersAlwaysAllow,
  pendingApproval
} from '../../domain/run-timeline';

const proposed = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  kind: 'file.write',
  summary: 'Registrar a decisão',
  target: `.spock/decisions/${id}.md`,
  ...extra
});

const required = (seq: number, actions: unknown[], approvalId = 'apr-0123456789ab'): TimelineEvent => ({
  seq,
  type: 'approval.required',
  data: { approvalId, executionId: 'ex-0123456789ab', actions }
});

const base: WorkflowSnapshot = {
  runId: 'run-1',
  projectId: 'p-aaaaaaaaaaaa',
  kind: 'workflow',
  state: 'running',
  lastSeq: 1,
  events: [
    { seq: 0, type: 'run.state', data: { state: 'running' } },
    { seq: 1, type: 'workflow.started', data: {} }
  ],
  result: null
};

describe('linha do tempo da execução', () => {
  it('aceita só o próximo número e ignora repetido ou atrasado', () => {
    const view = fromSnapshot(base);
    const next = applyLive(view, { seq: 2, type: 'agent.started', data: { agentId: 'architecture' } });
    expect(next.gap).toBe(false);
    expect(next.view.lastSeq).toBe(2);
    expect(applyLive(next.view, { seq: 2, type: 'agent.started', data: {} }).view).toBe(next.view);
    expect(applyLive(next.view, { seq: 1, type: 'workflow.started', data: {} }).view).toBe(next.view);
  });

  it('acusa lacuna em vez de mostrar sequência com buraco', () => {
    const outcome = applyLive(fromSnapshot(base), { seq: 4, type: 'agent.completed', data: {} });
    expect(outcome.gap).toBe(true);
    expect(outcome.view.events.map((event) => event.seq)).toEqual([0, 1]);
  });

  it('um retrato novo completa o que faltou sem duplicar', () => {
    const first = fromSnapshot(base);
    const merged = fromSnapshot(
      {
        ...base,
        lastSeq: 3,
        events: [
          { seq: 2, type: 'x', data: {} },
          { seq: 3, type: 'y', data: {} }
        ]
      },
      first
    );
    expect(merged.events.map((event) => event.seq)).toEqual([0, 1, 2, 3]);
    expect(merged.lastSeq).toBe(3);
  });

  it('o estado acompanha run.state e run.completed', () => {
    const done = applyLive(fromSnapshot(base), { seq: 2, type: 'run.completed', data: { state: 'failed' } });
    expect(done.view.snapshot.state).toBe('failed');
  });

  it('descreve só o que aconteceu e esconde eventos internos', () => {
    expect(describeEvent({ seq: 1, type: 'agent.completed', data: { agentId: 'architecture' } })).toBe(
      'Arquitetura concluiu'
    );
    expect(describeEvent({ seq: 1, type: 'agent.started', data: { agentId: 'planning' } })).toBe(
      'Planejamento começou'
    );
    expect(describeEvent({ seq: 1, type: 'context.retrieved', data: { filePath: 'docs/a.md' } })).toBe(
      'Trecho recuperado de docs/a.md'
    );
    expect(describeEvent({ seq: 1, type: 'run.state', data: { state: 'running' } })).toBeNull();
    expect(describeEvent({ seq: 1, type: 'desconhecido', data: {} })).toBeNull();
  });

  it('diz que a ação foi aprovada por regra e qual, sem inventar quando o evento vem incompleto', () => {
    const granted = {
      approvalId: 'apr-0123456789ab',
      executionId: 'ex-0123456789ab',
      ruleIds: ['rul-0123456789ab', 'rul-ba9876543210'],
      actionIds: ['act-a'],
      at: '2026-12-01T09:00:00.0000000+00:00'
    };

    expect(describeEvent({ seq: 2, type: 'approval.auto_granted', data: granted })).toBe(
      'Aprovada pela regra "sempre permitir" rul-0123456789ab, rul-ba9876543210, sem esperar por você'
    );
    expect(describeEvent({ seq: 2, type: 'approval.auto_granted', data: { approvalId: 'apr-0123456789ab' } })).toBe(
      'Aprovada por uma regra "sempre permitir", sem esperar por você'
    );
  });
});

describe('aprovação pendente e "sempre permitir"', () => {
  it('lê as ações e o sinal do motor de que uma regra pode cobri-las', () => {
    const pending = pendingApproval([required(1, [proposed('act-a', { alwaysAllowable: true }), proposed('act-b')])]);

    expect(pending?.approvalId).toBe('apr-0123456789ab');
    expect(pending?.actions.map((action) => action.alwaysAllowable)).toEqual([true, false]);
  });

  it('só oferece a regra quando toda ação traz o sinal, nunca por conta própria', () => {
    const covered = pendingApproval([required(1, [proposed('act-a', { alwaysAllowable: true })])]);
    const mixed = pendingApproval([required(1, [proposed('act-a', { alwaysAllowable: true }), proposed('act-b')])]);
    const plain = pendingApproval([required(1, [proposed('act-a')])]);
    const none = pendingApproval([required(1, [])]);

    expect(offersAlwaysAllow(covered)).toBe(true);
    expect(offersAlwaysAllow(mixed)).toBe(false);
    expect(offersAlwaysAllow(plain)).toBe(false);
    expect(offersAlwaysAllow(none)).toBe(false);
    expect(offersAlwaysAllow(null)).toBe(false);
  });

  it('o sinal tem de ser exatamente verdadeiro: outro valor invalida a pausa em vez de abrir a oferta', () => {
    expect(pendingApproval([required(1, [proposed('act-a', { alwaysAllowable: 'sim' })])])).toBeNull();
  });

  it('os tipos da regra são os das ações marcadas, sem repetir, e vazios quando a oferta não vale', () => {
    const covered = pendingApproval([
      required(1, [
        proposed('act-a', { alwaysAllowable: true }),
        proposed('act-b', { alwaysAllowable: true }),
        proposed('act-c', { alwaysAllowable: true, kind: 'file.delete' })
      ])
    ]);

    expect(alwaysAllowKinds(covered, [])).toEqual([]);
    expect(alwaysAllowKinds(covered, ['act-a', 'act-b'])).toEqual(['file.write']);
    expect(alwaysAllowKinds(covered, ['act-b', 'act-c'])).toEqual(['file.write', 'file.delete']);
    expect(alwaysAllowKinds(pendingApproval([required(1, [proposed('act-a')])]), ['act-a'])).toEqual([]);
    expect(alwaysAllowKinds(null, ['act-a'])).toEqual([]);
  });

  it('uma pausa aprovada por regra depois dela não espera ninguém, mas uma pausa nova volta a esperar', () => {
    const granted: TimelineEvent = {
      seq: 2,
      type: 'approval.auto_granted',
      data: {
        approvalId: 'apr-0123456789ab',
        executionId: 'ex-0123456789ab',
        ruleIds: ['rul-0123456789ab'],
        actionIds: ['act-a'],
        at: '2026-12-01T09:00:00.0000000+00:00'
      }
    };
    const next = required(3, [proposed('act-b')], 'apr-ffffffffffff');

    expect(pendingApproval([required(1, [proposed('act-a')]), granted])).toBeNull();
    expect(pendingApproval([required(1, [proposed('act-a')]), granted, next])?.approvalId).toBe('apr-ffffffffffff');
  });
});
