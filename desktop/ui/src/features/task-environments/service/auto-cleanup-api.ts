import type { EngineClient } from '@/shared/api';
import { autoCleanupResultSchema, type AutoCleanupState } from '@/shared/schema';

/** Só lê a escolha da pessoa e o que a última limpeza automática fez. */
export async function readAutoCleanup(client: EngineClient): Promise<AutoCleanupState> {
  return (await client.request('repo.autocleanup', {}, autoCleanupResultSchema)).autoCleanup;
}

/** Liga, desliga ou muda a idade mínima. Não apaga nada: a limpeza só roda pelo app ao abrir (`runAutoCleanup`). */
export async function configureAutoCleanup(
  client: EngineClient,
  change: { enabled?: boolean; minIdleDays?: number }
): Promise<AutoCleanupState> {
  return (await client.request('repo.autocleanup', change, autoCleanupResultSchema)).autoCleanup;
}

/** O motor decide se há o que fazer: desligada, ou já rodou há menos de um dia, não faz nada. */
export async function runAutoCleanup(client: EngineClient): Promise<AutoCleanupState> {
  return (await client.request('repo.autocleanup', { run: true }, autoCleanupResultSchema)).autoCleanup;
}
