import type { IdeDiagnostics } from '@/shared/schema';

import { IDE_NAMES } from './ide-setup';

/** O Spock registrou o servidor MCP numa ferramenta a pedido da pessoa, e quando. */
export interface McpRegistration {
  ide: string;
  at: string;
}

/**
 * Se a ferramenta de IA da pessoa está ligada ao Spock neste projeto. É outra coisa que o modelo de IA do motor: aqui a
 * ferramenta consulta o Spock; lá o Spock consulta um provedor.
 */
export type McpStatus =
  | { state: 'checking' }
  /** O motor não respondeu e a tela não registrou nada: não dá para dizer que falta, só que não se sabe. */
  | { state: 'unknown' }
  | { state: 'missing' }
  | { state: 'configured'; tools: readonly string[]; lastUsedAt: string | null };

/**
 * O Spock só enxerga a configuração de três modos: os arquivos do Harness no projeto, a primeira consulta que a
 * ferramenta fez e o registro feito por esta tela. Quem configurou à mão aparece quando a ferramenta consulta o Spock.
 * `diagnostics` é `undefined` enquanto o motor não respondeu e `null` quando falhou.
 */
export function mcpStatus(
  diagnostics: IdeDiagnostics | null | undefined,
  registrations: readonly McpRegistration[]
): McpStatus {
  const ids = new Set(registrations.map((registration) => registration.ide));
  let lastUsedAt: string | null = null;

  for (const ide of diagnostics?.ides ?? []) {
    if (ide.configured || ide.lastActivityAt !== null) ids.add(ide.id);
    if (ide.lastActivityAt !== null && (lastUsedAt === null || ide.lastActivityAt > lastUsedAt)) {
      lastUsedAt = ide.lastActivityAt;
    }
  }

  if (ids.size === 0) {
    if (diagnostics === undefined) return { state: 'checking' };
    return diagnostics === null ? { state: 'unknown' } : { state: 'missing' };
  }
  const names = new Map<string, string>((diagnostics?.ides ?? []).map((ide) => [ide.id, ide.name]));
  return {
    state: 'configured',
    tools: [...ids].map((id) => names.get(id) ?? IDE_NAMES[id] ?? id),
    lastUsedAt
  };
}
