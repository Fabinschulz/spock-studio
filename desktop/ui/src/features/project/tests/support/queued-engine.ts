import { vi } from 'vitest';

import type { EngineClient } from '@/shared/api';

/**
 * Cada método tem a própria fila de respostas; a última se repete. Um erro na fila é lançado como o motor o lançaria, e uma
 * função responde conforme os parâmetros do pedido (o mesmo método para projetos diferentes).
 */
export function queuedClient(queues: Record<string, unknown[]>) {
  const pending = Object.fromEntries(Object.entries(queues).map(([method, replies]) => [method, [...replies]]));
  const request = vi.fn(async (method: string, params: unknown, schema: { parse(value: unknown): unknown }) => {
    const queue = pending[method];
    if (!queue) throw new Error(`método inesperado: ${method}`);
    const next = queue.length > 1 ? queue.shift() : queue[0];
    const reply = typeof next === 'function' ? (next as (params: unknown) => unknown)(params) : next;
    if (reply instanceof Error) throw reply;
    return schema.parse(reply);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

export type QueuedRequest = ReturnType<typeof queuedClient>['request'];

export const callsOf = (request: QueuedRequest, method: string) =>
  request.mock.calls.filter(([called]) => called === method);
