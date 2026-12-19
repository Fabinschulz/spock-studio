import type { EngineClient } from '@/shared/api';
import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { REFRESH_PROGRESS_INTERVAL_MS, useRefreshProgress } from '../../hooks/use-refresh-progress';

const projectId = 'p-aaaaaaaaaaaa';

const writing = (pending: number) => ({
  startedAt: '2026-12-04T09:00:00+00:00',
  stage: 'writing',
  sources: 10,
  written: 10 - pending,
  pending
});

/** Cada leitura devolve a próxima resposta da fila; a última se repete. */
function clientThat(answers: (ReturnType<typeof writing> | null | Error)[]): EngineClient {
  let read = 0;
  return {
    request: vi.fn(async () => {
      const answer = answers[Math.min(read++, answers.length - 1)]!;
      if (answer instanceof Error) throw answer;
      return { projectId, progress: answer, last: null };
    }),
    onEvent: vi.fn()
  } as unknown as EngineClient;
}

const settle = () => act(async () => void (await vi.advanceTimersByTimeAsync(0)));
const interval = () => act(async () => void (await vi.advanceTimersByTimeAsync(REFRESH_PROGRESS_INTERVAL_MS)));

describe('andamento da atualização do índice', () => {
  beforeEach(() => void vi.useFakeTimers());
  afterEach(() => void vi.useRealTimers());

  it('sem atualização rodando, lê uma vez, não consulta de novo e não avisa término', async () => {
    const client = clientThat([null]);
    const finished = vi.fn();

    const { result } = renderHook(() => useRefreshProgress(client, projectId, finished));
    await settle();
    await interval();

    expect(result.current.progress).toBeNull();
    expect(client.request).toHaveBeenCalledTimes(1);
    expect(client.request).toHaveBeenCalledWith(
      'engineering.knowledge.refresh.status',
      { projectId },
      expect.anything()
    );
    expect(finished).not.toHaveBeenCalled();
  });

  it('com atualização rodando, consulta a cada intervalo e avisa uma vez quando ela termina', async () => {
    const client = clientThat([writing(6), writing(2), null]);
    const finished = vi.fn();

    const { result } = renderHook(() => useRefreshProgress(client, projectId, finished));
    await settle();
    expect(result.current.progress?.pending).toBe(6);

    await interval();
    expect(result.current.progress?.pending).toBe(2);
    expect(finished).not.toHaveBeenCalled();

    await interval();
    expect(result.current.progress).toBeNull();
    expect(finished).toHaveBeenCalledTimes(1);

    await interval();
    expect(client.request).toHaveBeenCalledTimes(3);
  });

  it('quem pede para acompanhar é avisado mesmo que a atualização acabe antes da primeira leitura', async () => {
    const client = clientThat([null]);
    const finished = vi.fn();
    const { result } = renderHook(() => useRefreshProgress(client, projectId, finished));
    await settle();

    act(() => result.current.follow());
    await settle();

    expect(client.request).toHaveBeenCalledTimes(2);
    expect(finished).toHaveBeenCalledTimes(1);
  });

  it('a falha da leitura tira o andamento da tela e para a consulta, sem lançar', async () => {
    const client = clientThat([writing(6), new Error('O motor não respondeu.')]);
    const finished = vi.fn();

    const { result } = renderHook(() => useRefreshProgress(client, projectId, finished));
    await settle();
    await interval();
    await interval();

    expect(result.current.progress).toBeNull();
    expect(client.request).toHaveBeenCalledTimes(2);
    expect(finished).not.toHaveBeenCalled();
  });

  it('ao sair da tela, a consulta para', async () => {
    const client = clientThat([writing(6)]);

    const { unmount } = renderHook(() => useRefreshProgress(client, projectId, vi.fn()));
    await settle();
    unmount();
    await interval();
    await interval();

    expect(client.request).toHaveBeenCalledTimes(1);
  });
});
