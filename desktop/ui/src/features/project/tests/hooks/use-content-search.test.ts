import { renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { knowledgeSearchSchema } from '@/shared/schema';

import { useContentSearch } from '../../hooks/use-content-search';

const hit = (kind: string) => ({
  path: kind === 'file' ? 'src/a.cs' : '@decision/a.md',
  startLine: 1,
  heading: '',
  stale: false,
  kind
});

const answer = (kind: string, withCounts: boolean) => ({
  projectId: 'p-aaaaaaaaaaaa',
  state: 'read',
  found: 1,
  withheld: 0,
  languageNote: null,
  hits: [hit(kind)],
  ...(withCounts ? { counts: { window: 50, areas: [{ area: 'file', count: 4, atLeast: false }] } } : {})
});

function engine(reply: (params: { areas?: string[] }) => unknown) {
  const request = vi.fn(
    async (_method: string, params: { areas?: string[] }, schema: { parse(value: unknown): unknown }) =>
      schema.parse(reply(params))
  );
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const FILES = ['file'];
const DECISIONS = ['decision'];

describe('useContentSearch', () => {
  it('pede as áreas escolhidas ao motor e devolve a contagem do índice junto dos trechos', async () => {
    const { client, request } = engine(() => answer('file', true));

    const { result } = renderHook(() => useContentSearch(client, 'p-1', 'romaneio', true, 'p-1', FILES));

    await waitFor(() => expect(result.current.status).toBe('ready'), { timeout: 2000 });
    expect(request).toHaveBeenCalledWith(
      'engineering.knowledge.search',
      { projectId: 'p-1', query: 'romaneio', areas: FILES },
      knowledgeSearchSchema
    );
    expect(result.current).toMatchObject({
      status: 'ready',
      counts: { window: 50, areas: [{ area: 'file', count: 4, atLeast: false }] }
    });
  });

  it('sem áreas, pede só arquivos como antes e a contagem vem nula', async () => {
    const { client, request } = engine(() => answer('file', false));

    const { result } = renderHook(() => useContentSearch(client, 'p-1', 'romaneio', true, 'p-1'));

    await waitFor(() => expect(result.current.status).toBe('ready'), { timeout: 2000 });
    expect(request).toHaveBeenCalledWith(
      'engineering.knowledge.search',
      { projectId: 'p-1', query: 'romaneio' },
      knowledgeSearchSchema
    );
    expect(result.current).toMatchObject({ status: 'ready', counts: null });
  });

  it('trocar as áreas descarta a resposta das anteriores: nunca mostra os trechos de uma área sob a outra', async () => {
    const { client } = engine((params) => answer(params.areas?.[0] ?? 'file', true));

    const { result, rerender } = renderHook(
      ({ areas }) => useContentSearch(client, 'p-1', 'romaneio', true, 'p-1', areas),
      { initialProps: { areas: FILES } }
    );
    await waitFor(() => expect(result.current.status).toBe('ready'), { timeout: 2000 });

    rerender({ areas: DECISIONS });

    expect(result.current).toEqual({ status: 'loading' });
    await waitFor(() => expect(result.current.status).toBe('ready'), { timeout: 2000 });
    expect(result.current).toMatchObject({ hits: [{ kind: 'decision' }] });
  });

  it('desligada ou com menos de três letras, não pergunta nada', async () => {
    const { client, request } = engine(() => answer('file', true));

    const off = renderHook(() => useContentSearch(client, 'p-1', 'romaneio', false, 'p-1', FILES));
    const short = renderHook(() => useContentSearch(client, 'p-1', 'ro', true, 'p-1', FILES));

    await new Promise((resolve) => setTimeout(resolve, 600));
    expect(request).not.toHaveBeenCalled();
    expect(off.result.current).toEqual({ status: 'idle' });
    expect(short.result.current).toEqual({ status: 'idle' });
  });

  it('uma falha do motor vira erro com a mensagem dele', async () => {
    const request = vi.fn(async () => {
      throw new Error('A busca no conteúdo falhou.');
    });
    const client = { request, onEvent: vi.fn() } as unknown as EngineClient;

    const { result } = renderHook(() => useContentSearch(client, 'p-1', 'romaneio', true, 'p-1', FILES));

    await waitFor(() => expect(result.current.status).toBe('error'), { timeout: 2000 });
    expect(result.current).toMatchObject({ message: 'A busca no conteúdo falhou.' });
  });
});
