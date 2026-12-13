import type { IdeDiagnostic } from '@/shared/schema';
import type { Tone } from '@/shared/components';

/** Motivos de divergência que o motor devolve, em palavras de gente. Um código novo aparece como veio. */
const DIVERGENCE_LABEL: Record<string, string> = {
  'not-configured': 'Não configurada',
  'files-outdated': 'Arquivos desatualizados',
  'context-stale': 'Contexto desatualizado',
  'never-seen': 'Nunca consultou o Spock',
  'recent-denials': 'Recusas recentes',
  'no-prompt-hook': 'Sem a checagem a cada pedido',
  'no-connection': 'Sem conexão com o Spock',
  'agents-md-missing': 'Falta o AGENTS.md'
};

const PARTIAL_CODES = new Set(['no-prompt-hook', 'agents-md-missing', 'no-connection', 'files-outdated']);

/** Configurada, mas com limite conhecido (ex.: Cursor sem hook por prompt). */
export function configuredChip(ide: Pick<IdeDiagnostic, 'configured' | 'divergences'>): {
  label: string;
  tone: Tone;
} {
  if (!ide.configured) return { label: 'Não configurada', tone: 'warning' };
  if (ide.divergences.some((item) => PARTIAL_CODES.has(item.code))) return { label: 'Parcial', tone: 'warning' };
  return { label: 'Configurada', tone: 'success' };
}

/** Motivos de recusa do acesso ao projeto. */
const DENIAL_LABEL: Record<string, string> = {
  PROJECT_NOT_BOUND: 'Projeto não ligado a esta ferramenta',
  POLICY_DENIED: 'Bloqueado pela política do projeto',
  PATH_NOT_ALLOWED: 'Caminho não permitido',
  PATH_OUT_OF_SCOPE: 'Caminho fora do projeto'
};

export const divergenceLabel = (code: string): string => DIVERGENCE_LABEL[code] ?? code;

export const denialLabel = (code: string): string => DENIAL_LABEL[code] ?? code;

/** O que a IDE fez, no passado, já com a ferramenta quando o motor a conhece. */
export function activityLabel(diagnostic: Pick<IdeDiagnostic, 'lastActivity' | 'lastTool'>): string {
  const tool = diagnostic.lastTool;
  switch (diagnostic.lastActivity) {
    case 'session-hook':
      return 'abriu uma sessão';
    case 'prompt-hook':
      return 'enviou um pedido';
    case 'mcp-tool':
      return tool ? `consultou a ferramenta ${tool}` : 'consultou uma ferramenta';
    case 'boot':
      return 'preparou um Boot';
    default:
      return 'agiu';
  }
}

/** A revisão ao encerrar o turno: o que garante que ela acontece, dito sem prometer o que a ferramenta não executa. */
export function endOfTurnText(mode: NonNullable<IdeDiagnostic['endOfTurn']>): string {
  return mode === 'enforced'
    ? 'Imposta: o Spock reabre o agente uma vez se ele encerrar com alteração sem revisão atual.'
    : 'Apenas sugerida: só o texto de instruções pede a revisão, e nada impede o agente de encerrar sem ela.';
}

export function contextChip(state: IdeDiagnostic['contextState']): { label: string; tone: Tone } {
  switch (state) {
    case 'current':
      return { label: 'Contexto atual', tone: 'success' };
    case 'stale':
      return { label: 'Contexto desatualizado', tone: 'warning' };
    default:
      return { label: 'Versão não conferida', tone: 'neutral' };
  }
}

/** O código com mais recusas; no empate fica o primeiro que o motor listou. */
export function mostFrequentDenial(byCode: IdeDiagnostic['denials']['byCode']): string | null {
  let best: { code: string; count: number } | null = null;
  for (const item of byCode) if (!best || item.count > best.count) best = item;
  return best?.code ?? null;
}

const SUPPORT_LABEL: Record<string, string> = {
  supported: 'suportado',
  partially_supported: 'parcial',
  unsupported: 'não suportado',
  not_verified: 'não verificado'
};

export function capabilitySupportLabel(support: string): string {
  return SUPPORT_LABEL[support] ?? support;
}
