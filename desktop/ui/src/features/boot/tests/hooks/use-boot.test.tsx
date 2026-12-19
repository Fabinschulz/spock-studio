import { act, renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import bootAnswered from '@contracts/fixtures/boot/start-answered.json';
import { bootResponseSchema } from '@/shared/schema';

import type { BootApi } from '../../service/boot-api';
import { createBootSession, type BootSessions } from '../../hooks/boot-session';
import { useBoot } from '../../hooks/use-boot';

const answered = bootResponseSchema.parse(bootAnswered);

function sessions(): BootSessions & { byProject: Map<string, ReturnType<typeof createBootSession>> } {
  const none = createBootSession();
  const byProject = new Map<string, ReturnType<typeof createBootSession>>();
  const of = (id: string | undefined) => {
    if (!id) return none;
    if (!byProject.has(id)) byProject.set(id, createBootSession());
    return byProject.get(id)!;
  };
  return { current: of('p-1'), of, byProject };
}

describe('useBoot com a conversa guardada fora da tela', () => {
  it('o pedido termina e o resultado fica guardado mesmo que a tela já tenha saído', async () => {
    let finish: (value: typeof answered) => void = () => undefined;
    const api = {
      start: vi.fn(() => new Promise<typeof answered>((resolve) => (finish = resolve)))
    } as unknown as BootApi;
    const shared = sessions();

    const first = renderHook(() => useBoot(api, shared));
    let pending: Promise<unknown> = Promise.resolve();
    act(() => {
      pending = first.result.current.request({ projectId: 'p-1', text: 'oi' });
    });
    expect(first.result.current.state.status).toBe('running');
    first.unmount();

    await act(async () => {
      finish(answered);
      await pending;
    });

    const second = renderHook(() => useBoot(api, shared));
    expect(second.result.current.state).toMatchObject({ status: 'ready', text: 'oi' });
  });

  it('o resultado cai na conversa do projeto do pedido, não na do que estiver aberto', async () => {
    const api = { start: vi.fn().mockResolvedValue(answered) } as unknown as BootApi;
    const shared = sessions();
    const { result } = renderHook(() => useBoot(api, shared));

    await act(async () => {
      await result.current.request({ projectId: 'p-2', text: 'oi' });
    });

    expect(shared.byProject.get('p-2')?.get().status).toBe('ready');
    expect(result.current.state.status).toBe('idle');
  });

  it('um segundo pedido na mesma conversa é descartado enquanto o primeiro roda', async () => {
    let finish: (value: typeof answered) => void = () => undefined;
    const api = {
      start: vi.fn(() => new Promise<typeof answered>((resolve) => (finish = resolve)))
    } as unknown as BootApi;
    const shared = sessions();
    const { result } = renderHook(() => useBoot(api, shared));

    let first: Promise<unknown> = Promise.resolve();
    act(() => {
      first = result.current.request({ projectId: 'p-1', text: 'um' });
    });
    let second: unknown = 'não rodou';
    await act(async () => {
      second = await result.current.request({ projectId: 'p-1', text: 'dois' });
    });

    expect(second).toBeNull();
    await act(async () => {
      finish(answered);
      await first;
    });
    await waitFor(() => expect(result.current.state.status).toBe('ready'));
    expect(api.start).toHaveBeenCalledTimes(1);
  });

  it('sem sessões de fora, guarda o estado por conta própria como antes', async () => {
    const api = { start: vi.fn().mockResolvedValue(answered) } as unknown as BootApi;
    const { result } = renderHook(() => useBoot(api));

    await act(async () => {
      await result.current.request({ text: 'oi' });
    });

    expect(result.current.state.status).toBe('ready');
  });
});
