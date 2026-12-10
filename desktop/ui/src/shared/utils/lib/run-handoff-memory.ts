import { z } from 'zod';

import { readPreference, writePreference } from './preference';

/**
 * Quais execuções já foram entregues a um agente para implementar. O motor não sabe disso (a implementação acontece no
 * agente, fora dele), então a tela de Execução só consegue dizer "falta conferir a entrega" se lembrar daqui. Fica só
 * neste computador; se o armazenamento faltar, a tela volta a oferecer a entrega, sem prejuízo.
 */

const KEY = 'spock.run-handoffs.v1';
const KEEP = 30;

const storeSchema = z.array(z.string().min(1));

function load(): string[] {
  const raw = readPreference(KEY);
  if (!raw) return [];
  try {
    const parsed = storeSchema.safeParse(JSON.parse(raw));
    return parsed.success ? parsed.data : [];
  } catch {
    return [];
  }
}

export function markRunHandedOff(runId: string): void {
  if (runId.length === 0) return;
  writePreference(KEY, JSON.stringify([...load().filter((id) => id !== runId), runId].slice(-KEEP)));
}

export function wasRunHandedOff(runId: string): boolean {
  return load().includes(runId);
}
