import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError } from '@/shared/api';
import { fakeReviewEngine } from '@/test/fake-review-engine';

import type { ReviewSourceView } from '../../hooks/use-review-center';
import { useReviewCenter } from '../../hooks/use-review-center';

const project = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const methods = (calls: { method: string }[]) => calls.map((call) => call.method).sort();
const itemsOf = (view: ReviewSourceView) => (view.state.status === 'ready' ? view.state.items : []);

beforeEach(() => vi.useFakeTimers({ shouldAdvanceTime: true }));
afterEach(() => vi.useRealTimers());

describe('useReviewCenter', () => {
  it('com projeto aberto, lê as execuções, o plano de modernização e a infraestrutura, uma vez cada', async () => {
    const { client, calls } = fakeReviewEngine();
    const { result } = renderHook(() => useReviewCenter(client, project));

    await waitFor(() => {
      expect(result.current.sources.runs.state.status).toBe('ready');
      expect(result.current.sources.modernization.state.status).toBe('ready');
      expect(result.current.sources.infrastructure.state.status).toBe('ready');
    });

    expect(methods(calls)).toEqual(['iac.operations', 'modernization.plan', 'run.list']);
    expect(calls.find((call) => call.method === 'modernization.plan')?.params).toEqual({
      projectId: project.projectId
    });
    expect(itemsOf(result.current.sources.runs)).toHaveLength(1);
    expect(itemsOf(result.current.sources.modernization).map((item) => item.title)).toEqual([
      'S2 · Interface do repositório'
    ]);
    expect(itemsOf(result.current.sources.infrastructure)).toHaveLength(1);
  });

  it('sem projeto, só as execuções são lidas: o plano é caro e só existe por projeto', async () => {
    const { client, calls } = fakeReviewEngine();
    const { result } = renderHook(() => useReviewCenter(client, null));

    await waitFor(() => expect(result.current.sources.runs.state.status).toBe('ready'));

    expect(methods(calls)).toEqual(['run.list']);
  });

  it('não lê de novo sozinho: nem com o tempo passando', async () => {
    const { client, calls } = fakeReviewEngine();
    const { result } = renderHook(() => useReviewCenter(client, project));
    await waitFor(() => expect(result.current.sources.infrastructure.state.status).toBe('ready'));
    const before = calls.length;

    await act(async () => {
      await vi.advanceTimersByTimeAsync(10 * 60_000);
    });

    expect(calls).toHaveLength(before);
  });

  it('ler de novo refaz as três leituras e passa por "lendo", para quem pediu ver que o motor trabalha', async () => {
    const { client, calls } = fakeReviewEngine();
    const { result } = renderHook(() => useReviewCenter(client, project));
    await waitFor(() => expect(result.current.sources.modernization.state.status).toBe('ready'));

    act(() => result.current.reloadAll());

    expect(result.current.sources.modernization.state.status).toBe('loading');
    await waitFor(() => expect(result.current.sources.modernization.state.status).toBe('ready'));
    expect(calls.filter((call) => call.method === 'modernization.plan')).toHaveLength(2);
    expect(calls.filter((call) => call.method === 'run.list')).toHaveLength(2);
  });

  it('uma origem que falha não derruba as outras, e a mensagem do motor chega à tela', async () => {
    const { client } = fakeReviewEngine({
      'modernization.plan': () => {
        throw new EngineError('PLAN_UNREADABLE', 'O plano está ilegível.');
      },
      'iac.operations': () => {
        throw new Error('rede');
      }
    });
    const { result } = renderHook(() => useReviewCenter(client, project));

    await waitFor(() => expect(result.current.sources.infrastructure.state.status).toBe('error'));

    expect(result.current.sources.runs.state.status).toBe('ready');
    expect(result.current.sources.modernization.state).toEqual({ status: 'error', message: 'O plano está ilegível.' });
    expect(result.current.sources.infrastructure.state).toEqual({
      status: 'error',
      message: 'Não foi possível ler os planos de infraestrutura.'
    });
  });

  it('tentar de novo numa origem só refaz a leitura dela', async () => {
    let fail = true;
    const { client, calls } = fakeReviewEngine({
      'iac.operations': () => {
        if (fail) throw new Error('rede');
        return { operations: [] };
      }
    });
    const { result } = renderHook(() => useReviewCenter(client, project));
    await waitFor(() => expect(result.current.sources.infrastructure.state.status).toBe('error'));
    fail = false;

    act(() => result.current.sources.infrastructure.reload());

    await waitFor(() => expect(result.current.sources.infrastructure.state.status).toBe('ready'));
    expect(calls.filter((call) => call.method === 'iac.operations')).toHaveLength(2);
    expect(calls.filter((call) => call.method === 'modernization.plan')).toHaveLength(1);
  });

  it('trocar de projeto volta a ler e não mostra o plano do anterior', async () => {
    const { client, calls } = fakeReviewEngine();
    const { result, rerender } = renderHook(({ selected }) => useReviewCenter(client, selected), {
      initialProps: { selected: project }
    });
    await waitFor(() => expect(result.current.sources.modernization.state.status).toBe('ready'));

    rerender({ selected: { ...project, projectId: 'p-000000000002', displayName: 'Outro' } });

    expect(result.current.sources.modernization.state.status).toBe('loading');
    await waitFor(() => expect(result.current.sources.modernization.state.status).toBe('ready'));
    expect(itemsOf(result.current.sources.modernization)[0]?.projectName).toBe('Outro');
    expect(calls.filter((call) => call.method === 'modernization.plan').map((call) => call.params.projectId)).toEqual([
      'p-000000000001',
      'p-000000000002'
    ]);
  });
});
