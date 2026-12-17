import { readPreference, writePreference } from '@/shared/utils';
import { z } from 'zod';

/**
 * "Agora não" na sugestão do perfil de Qualidade: vale para aquela tarefa (projeto e branch), neste computador. Só a sugestão pode ser
 * dispensada; a oferta de iniciar os testes, para quem já tem o perfil, é uma ação e não incomoda.
 */
const KEY = 'spock.qa-offer-dismissed.v1';
const KEEP = 50;

const storeSchema = z.array(z.string());

const entry = (projectId: string, branch: string) => `${projectId}|${branch}`;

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

export function isProfileSuggestionDismissed(projectId: string, branch: string): boolean {
  return load().includes(entry(projectId, branch));
}

export function dismissProfileSuggestion(projectId: string, branch: string): void {
  const kept = load().filter((value) => value !== entry(projectId, branch));
  kept.push(entry(projectId, branch));
  writePreference(KEY, JSON.stringify(kept.slice(-KEEP)));
}
