import type { IdeDiagnostic, IdeDiagnostics } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

export interface IdeToolRow {
  id: string;
  name: string;
  configured: boolean;
  /** A última vez que a ferramenta consultou o Spock, em uma frase; ou o que se sabe quando nunca consultou. */
  lastQuery: string;
  /** O que o motor achou fora do esperado nessa ferramenta, no texto dele. */
  divergences: string[];
}

const ACTIVITY: Record<NonNullable<IdeDiagnostic['lastActivity']>, string> = {
  'session-hook': 'abertura de sessão',
  'prompt-hook': 'pedido',
  'mcp-tool': 'ferramenta MCP',
  boot: 'Boot'
};

function lastQueryText(ide: IdeDiagnostic, now: number): string {
  if (ide.lastActivityAt === null) return 'Nenhuma consulta registrada neste projeto';
  const what = [ide.lastActivity ? ACTIVITY[ide.lastActivity] : null, ide.lastTool].filter(Boolean).join(': ');
  return `Última consulta ${formatEngineDate(ide.lastActivityAt, now)}${what ? ` (${what})` : ''}`;
}

export function ideToolRows(diagnostics: IdeDiagnostics, now: number = Date.now()): IdeToolRow[] {
  return diagnostics.ides.map((ide) => ({
    id: ide.id,
    name: ide.name,
    configured: ide.configured,
    lastQuery: lastQueryText(ide, now),
    divergences: ide.divergences.map((divergence) => divergence.message)
  }));
}
