import type { KnowledgeReachItem, KnowledgeReachReport, PathStrength } from '@/shared/schema';

import { count } from '../knowledge-text';

/** A profundidade que o motor usa quando o pedido não diz (a 3 é o padrão do contrato; a 6 é o teto medido em tempo interativo). */
export const REACH_DEFAULT_DEPTH = 3;
export const REACH_MAX_DEPTH = 6;

/** A faixa do caminho em palavras: é uma faixa nomeada pela menor classe de confiança das relações dele, nunca uma probabilidade. */
export const STRENGTH_LABEL: Record<PathStrength, string> = {
  strong: 'Caminho forte',
  probable: 'Caminho provável',
  possible: 'Caminho possível'
};

export const STRENGTH_MEANING: Record<PathStrength, string> = {
  strong: 'todas as relações do caminho estão explícitas no código',
  probable: 'alguma relação do caminho foi inferida',
  possible: 'há dúvida no caminho: uma chave pode levar a mais de um arquivo'
};

export const distanceText = (distance: number) =>
  distance === 1 ? 'dependente direto' : `${distance} saltos de distância`;

/** Os arquivos entre o arquivo escolhido e o dependente: o caminho sem as duas pontas. Vazio num dependente direto. */
export const viaOf = (item: KnowledgeReachItem): string[] => item.way.route.slice(1, -1);

/** Onde o extrator viu a relação: o arquivo e as linhas, nunca o trecho. */
export function evidenceText(evidence: { file: string; startLine: number; endLine: number }): string {
  const lines =
    evidence.endLine > evidence.startLine
      ? `linhas ${evidence.startLine} a ${evidence.endLine}`
      : `linha ${evidence.startLine}`;
  return `${evidence.file}, ${lines}`;
}

/** Quantos arquivos o mapa liga ao escolhido, e o quanto da lista a tela mostra. */
export function reachSummary(report: KnowledgeReachReport): string {
  const { total, dependents, reach } = report;
  const found = count(total, 'arquivo depende deste', 'arquivos dependem deste');
  const shown = dependents.length < total ? `, e a lista mostra ${dependents.length}` : '';
  return `${found} até ${count(reach.depth, 'salto', 'saltos')}${shown}.`;
}

/** O que os tetos da travessia tiraram; vazio quando nada foi cortado. */
export function cutText(cut: KnowledgeReachReport['reach']['cut']): string | null {
  if (cut.omitted === 0) return null;
  const parts = [
    ...cut.byDepth.map((step) => `salto ${step.depth}: ${step.omitted}`),
    ...(cut.byTotal > 0 ? [`teto total: ${cut.byTotal}`] : [])
  ];
  return `A travessia viu ${count(cut.omitted, 'arquivo a mais', 'arquivos a mais')} e não os mostrou (${parts.join('; ')}). Saem primeiro os de caminho mais fraco.`;
}

/** O que mudou depois da indexação, ou o aviso de que o disco não foi conferido (que não é o mesmo que "nada mudou"). */
export function staleText(stale: KnowledgeReachReport['reach']['stale']): string | null {
  if (!stale.checked) return 'O disco não foi conferido: o mapa pode estar atrasado em relação aos arquivos.';
  if (stale.files.length === 0) return null;
  return `${count(stale.files.length, 'arquivo do caminho mudou', 'arquivos do caminho mudaram')} depois da indexação: ${stale.files.join(', ')}. A relação que o mapa tem deles pode estar velha.`;
}

export function blindSpotText(spot: { detail: string; where: string | null }): string {
  return spot.where ? `${spot.detail} (${spot.where})` : spot.detail;
}

/** As limitações da resposta que os pontos cegos ainda não dizem: a frase de aproximação aparece nos dois e não se repete. */
export const extraLimitations = (report: KnowledgeReachReport): string[] =>
  report.limitations.filter((text) => !report.reach.blindSpots.some((spot) => spot.detail === text));
