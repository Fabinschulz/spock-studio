import type { McpServer } from '@/shared/schema';

/** Onde o servidor roda: `local` é um programa na máquina, `remote` é um endereço. Um tipo novo cai em `unknown`. */
export type McpReach = 'local' | 'remote' | 'unknown';

export interface McpTransportInfo {
  label: string;
  /** O começo da frase que diz o que `server.runs` é. */
  runs: string;
  reach: McpReach;
}

const TRANSPORT: Record<string, McpTransportInfo> = {
  stdio: { label: 'Programa local', runs: 'Roda na sua máquina o programa', reach: 'local' },
  http: { label: 'Servidor remoto', runs: 'Conecta no servidor', reach: 'remote' },
  sse: { label: 'Servidor remoto (SSE)', runs: 'Conecta no servidor', reach: 'remote' },
  unknown: { label: 'Tipo não identificado', runs: 'Declarado como', reach: 'unknown' }
};

/** Um tipo que o motor passe a devolver aparece como veio, sem inventar o que ele significa. */
export function transportInfo(transport: string): McpTransportInfo {
  return TRANSPORT[transport] ?? { label: transport, runs: 'Declarado como', reach: 'unknown' };
}

export interface McpSummary {
  total: number;
  local: number;
  remote: number;
  unknown: number;
  /** Servidores com ao menos uma credencial escrita no arquivo. */
  withLiteralSecrets: number;
}

export function summarizeMcp(servers: readonly McpServer[]): McpSummary {
  const summary: McpSummary = { total: servers.length, local: 0, remote: 0, unknown: 0, withLiteralSecrets: 0 };
  for (const server of servers) {
    summary[transportInfo(server.transport).reach] += 1;
    if (server.literalSecrets.length > 0) summary.withLiteralSecrets += 1;
  }
  return summary;
}

/** "2 locais · 1 remoto": só o que existe, para o indicador não listar zeros. */
export function reachBreakdown(summary: McpSummary): string {
  const parts: string[] = [];
  if (summary.local > 0) parts.push(`${summary.local} ${summary.local === 1 ? 'local' : 'locais'}`);
  if (summary.remote > 0) parts.push(`${summary.remote} ${summary.remote === 1 ? 'remoto' : 'remotos'}`);
  if (summary.unknown > 0) {
    parts.push(
      `${summary.unknown} ${summary.unknown === 1 ? 'de tipo não identificado' : 'de tipos não identificados'}`
    );
  }
  return parts.join(' · ');
}

/** Quantas variáveis o servidor declara e quantas vêm do ambiente, em uma linha. */
export function envBreakdown(server: McpServer): string {
  const total = server.env.length;
  const referenced = server.env.filter((variable) => variable.referenced).length;
  const noun = total === 1 ? 'variável' : 'variáveis';
  return `${total} ${noun} · ${referenced} ${referenced === 1 ? 'vem' : 'vêm'} do ambiente`;
}
