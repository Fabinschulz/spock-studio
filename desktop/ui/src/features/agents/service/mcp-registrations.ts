import { readPreference, savePreference } from '@/shared/utils';

import type { McpRegistration } from '../domain/mcp-status';

const keyFor = (projectId: string) => `spock.ide.registered.${projectId}`;

/** O que o motor não guarda: o registro do servidor na ferramenta é da conta da pessoa, fora do projeto. */
export function readMcpRegistrations(projectId: string): McpRegistration[] {
  const raw = readPreference(keyFor(projectId));
  if (!raw) return [];
  try {
    const value: unknown = JSON.parse(raw);
    if (!Array.isArray(value)) return [];
    return value.filter(
      (item): item is McpRegistration =>
        typeof item === 'object' &&
        item !== null &&
        typeof (item as McpRegistration).ide === 'string' &&
        typeof (item as McpRegistration).at === 'string'
    );
  } catch {
    return [];
  }
}

/** Uma ferramenta tem um registro só por projeto: registrar de novo troca a data. */
export function recordMcpRegistration(projectId: string, ide: string, at: Date = new Date()): void {
  const others = readMcpRegistrations(projectId).filter((registration) => registration.ide !== ide);
  savePreference(keyFor(projectId), JSON.stringify([...others, { ide, at: at.toISOString() }]));
}
