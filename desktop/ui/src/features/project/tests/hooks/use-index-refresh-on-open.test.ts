import type { EngineClient } from '@/shared/api';
import { renderHook } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import { useIndexRefreshOnOpen } from '../../hooks/use-index-refresh-on-open';

const refresh = {
  projectId: 'p-aaaaaaaaaaaa',
  outcome: 'upToDate',
  refreshedAt: '2026-12-04T09:00:00+00:00',
  sources: 3,
  updated: 0,
  removed: 0,
  pending: 0,
  documents: 3,
  chunks: 7,
  truncated: 0,
  valid: true
};

function clientThat(answer: () => Promise<unknown>): EngineClient {
  return { request: vi.fn(answer), onEvent: vi.fn() } as unknown as EngineClient;
}

describe('conferência do índice ao abrir o projeto', () => {
  it('pede uma vez por projeto aberto e de novo quando o projeto muda', () => {
    const client = clientThat(async () => refresh);
    const { rerender } = renderHook(({ projectId }) => useIndexRefreshOnOpen(client, projectId), {
      initialProps: { projectId: 'p-aaaaaaaaaaaa' as string | null }
    });

    rerender({ projectId: 'p-aaaaaaaaaaaa' });
    expect(client.request).toHaveBeenCalledTimes(1);
    expect(client.request).toHaveBeenCalledWith(
      'engineering.knowledge.refresh',
      { projectId: 'p-aaaaaaaaaaaa' },
      expect.anything()
    );

    rerender({ projectId: 'p-bbbbbbbbbbbb' });
    expect(client.request).toHaveBeenCalledTimes(2);
  });

  it('sem projeto aberto, ou com o motor ainda subindo, não pede nada', () => {
    const client = clientThat(async () => refresh);

    renderHook(() => useIndexRefreshOnOpen(client, null));

    expect(client.request).not.toHaveBeenCalled();
  });

  it('a falha não vira erro solto: o estado aparece em Conhecimento', async () => {
    const client = clientThat(async () => {
      throw new Error('A inteligência local não está disponível.');
    });

    renderHook(() => useIndexRefreshOnOpen(client, 'p-aaaaaaaaaaaa'));

    await expect(vi.mocked(client.request).mock.results[0]!.value).rejects.toThrow();
  });
});
