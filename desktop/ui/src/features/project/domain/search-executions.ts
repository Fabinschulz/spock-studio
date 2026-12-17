import type { Tone } from '@/shared/components';
import type {
  SearchExecutionResult,
  SearchExecutionSummary,
  SearchSummary,
  SearchTracePass,
  SearchTraceResult,
  SearchTraceRound
} from '@/shared/schema';
import { plural } from '@/shared/utils';

/**
 * O texto e as unidades da área Busca. Cada número sai do registro como veio: aqui só se escolhe quantas casas mostrar e
 * com que palavra. Nada é normalizado, invertido ou transformado em percentual, fora a única razão que a definição das
 * métricas permite (buscas sem resultado sobre buscas feitas num índice), sempre com as duas contagens ao lado.
 */

const ORIGIN_LABEL: Record<string, string> = {
  'ide.search': 'IDE · search_project',
  'ide.promptBrief': 'IDE · resumo do pedido',
  'app.promptBrief': 'Aplicativo · resumo do pedido',
  'app.search': 'Aplicativo · busca por conteúdo',
  'app.conversation': 'Aplicativo · conversa da Home',
  'context.focus': 'Context Engine · evidência por foco',
  unspecified: 'Origem não informada'
};

export const originLabel = (origin: string): string => ORIGIN_LABEL[origin] ?? origin;

/** A ordem em que os desfechos aparecem na tabela, do que entregou ao que falhou. */
export const OUTCOME_ORDER = ['delivered', 'empty', 'withheld', 'notIndexed', 'failed'] as const;

const OUTCOME: Record<string, { label: string; tone: Tone; meaning: string }> = {
  delivered: { label: 'Entregou', tone: 'success', meaning: 'Ao menos um trecho chegou a quem pediu.' },
  empty: { label: 'Nada casou', tone: 'neutral', meaning: 'O índice existe e nenhum trecho casou com a consulta.' },
  withheld: {
    label: 'Tudo retido',
    tone: 'warning',
    meaning: 'Casou, mas nenhum trecho passou na conferência contra as regras de agora.'
  },
  notIndexed: { label: 'Sem índice', tone: 'neutral', meaning: 'O projeto não tinha índice na hora da busca.' },
  failed: { label: 'Falhou', tone: 'danger', meaning: 'A busca terminou em erro.' }
};

export const outcomeInfo = (outcome: string): { label: string; tone: Tone; meaning: string } =>
  OUTCOME[outcome] ?? { label: outcome, tone: 'neutral', meaning: 'Desfecho que esta versão da tela não conhece.' };

const KIND_LABEL: Record<string, string> = {
  file: 'Arquivo do projeto',
  decision: 'Decisão registrada',
  reference: 'Referência da organização',
  analysis: 'Análise de arquitetura',
  activity: 'Commit',
  knowledge: 'Conhecimento aprovado',
  shared: 'Biblioteca compartilhada',
  work: 'Execução ou revisão do Spock'
};

export const kindLabel = (kind: string): string => KIND_LABEL[kind] ?? kind;

const TIER_LABEL: Record<string, string> = { exact: 'nome exato', tail: 'membro final', stem: 'radical' };
export const tierLabel = (tier: string): string => TIER_LABEL[tier] ?? tier;

const ROUND_LABEL: Record<string, string> = { whole: 'Pergunta inteira', names: 'Só os nomes de código' };
export const roundLabel = (kind: string): string => ROUND_LABEL[kind] ?? kind;

const FUSION_LABEL: Record<string, string> = { channels: 'Entre canais', rounds: 'Entre rodadas' };
export const fusionLabel = (fusion: string): string => FUSION_LABEL[fusion] ?? fusion;

const LAP_LABEL: Record<string, string> = {
  expand: 'Expansão pelo glossário',
  lexical: 'Canal lexical',
  symbols: 'Canal de símbolos',
  fuse: 'Fusão, desempate e pesos',
  relations: 'Mapa estrutural'
};
export const lapLabel = (lap: string): string => LAP_LABEL[lap] ?? lap;

const number = (value: number, digits: Intl.NumberFormatOptions): string => value.toLocaleString('pt-BR', digits);

/** Milissegundos com no máximo uma casa: "3 ms", "12,5 ms". */
export const formatMs = (value: number): string => `${number(value, { maximumFractionDigits: 1 })} ms`;

/** A nota final e as parcelas do RRF, sempre com as 6 casas em que o índice as calcula. Nunca com "%". */
export const formatScore = (value: number): string =>
  number(value, { minimumFractionDigits: 6, maximumFractionDigits: 6 });

/** O BM25 bruto do FTS5, com o sinal que ele tem: negativo, e menor é melhor. */
export const formatBm25 = (value: number): string =>
  number(value, { minimumFractionDigits: 4, maximumFractionDigits: 4 });

/** Um peso ou fator, como o código o define: "0,5", "1". */
export const formatFactor = (value: number): string => number(value, { maximumFractionDigits: 4 });

/** `2026-12-07` vira `07/12/2026`. O dia já vem do motor no fuso de quem lê: não passa por `Date`, que o deslocaria. */
export function formatDay(day: string): string {
  const [year, month, date] = day.split('-');
  return year && month && date ? `${date}/${month}/${year}` : day;
}

/** "2 de 3 (67%)": a razão só aparece com o numerador e o denominador ao lado, e some quando não há denominador. */
export function fraction(part: number, total: number): string {
  if (total === 0) return `${part} de ${total}`;
  return `${part} de ${total} (${Math.round((part / total) * 100)}%)`;
}

export function noResultHint(summary: SearchSummary): string {
  if (summary.noResult.searched === 0) return 'Nenhuma busca guardada consultou um índice.';
  const empty = summary.outcomes.empty ?? 0;
  const withheld = summary.outcomes.withheld ?? 0;
  return `Das buscas feitas num índice: ${empty} em que nada casou, ${withheld} em que tudo foi retido.`;
}

/** O texto da consulta numa linha da lista, ou por que ele não está lá. */
export function queryText(execution: Pick<SearchExecutionSummary, 'query' | 'queryLength'>): string {
  return execution.query ?? `Texto não guardado (${plural(execution.queryLength, 'caractere', 'caracteres')})`;
}

export function deliveryState(result: SearchExecutionResult): { label: string; tone: Tone; detail: string | null } {
  if (!result.delivered) {
    return {
      label: 'Retido',
      tone: 'warning',
      detail: 'Não foi entregue: o arquivo saiu das regras de conhecimento, não existe mais ou é de fonte externa.'
    };
  }
  if (result.stale) {
    return { label: 'Entregue, defasado', tone: 'warning', detail: 'O arquivo mudou depois da indexação.' };
  }
  if (result.staleVia > 0) {
    return {
      label: 'Entregue',
      tone: 'info',
      detail: `Depende de ${plural(result.staleVia, 'arquivo que mudou', 'arquivos que mudaram')} depois da indexação.`
    };
  }
  return { label: 'Entregue', tone: 'success', detail: null };
}

export type ChannelKey = 'lexical' | 'symbol' | 'both' | 'map' | 'unknown';

const CHANNEL_LABEL: Record<ChannelKey, string> = {
  lexical: 'Lexical',
  symbol: 'Símbolos',
  both: 'Lexical e símbolos',
  map: 'Mapa estrutural',
  unknown: 'Não informado'
};

function passChannel(pass: SearchTracePass): ChannelKey {
  if (pass.lexical && pass.symbol) return 'both';
  if (pass.lexical) return 'lexical';
  if (pass.symbol) return 'symbol';
  if (pass.relation && 'injectedBy' in pass.relation) return 'map';
  return 'unknown';
}

/**
 * Os canais de verdade de um resultado, lidos das rodadas em que ele apareceu. Não usa o rótulo `fused` do índice, que tem
 * dois sentidos.
 */
export function resultChannels(result: SearchTraceResult): ChannelKey {
  const seen = new Set(result.passes.map(passChannel));
  seen.delete('unknown');
  if (seen.size === 0) return 'unknown';
  if (seen.has('both') || (seen.has('lexical') && seen.has('symbol'))) return 'both';
  if (seen.has('lexical')) return 'lexical';
  if (seen.has('symbol')) return 'symbol';
  return 'map';
}

export const channelLabel = (channel: ChannelKey): string => CHANNEL_LABEL[channel];

export interface FunnelStep {
  label: string;
  /** `in` soma candidatos, `out` tira, `total` é uma contagem do momento. */
  kind: 'in' | 'out' | 'total';
  value: number;
  hint?: string;
}

/**
 * O caminho dos candidatos numa rodada, com as contagens do rastro. A conta fecha:
 * `fundidos + incluídos - eliminados = devolvidos + fora do limite`.
 */
export function roundFunnel(round: SearchTraceRound, perChannelCap: number, perFile: number): FunnelStep[] {
  return [
    {
      label: 'Canal lexical (BM25)',
      kind: 'in',
      value: round.candidates.lexical,
      hint: `teto de ${perChannelCap} por canal`
    },
    {
      label: 'Canal de símbolos',
      kind: 'in',
      value: round.candidates.symbol,
      hint: `teto de ${perChannelCap} por canal`
    },
    {
      label: 'Trechos distintos depois da fusão',
      kind: 'total',
      value: round.candidates.fused,
      hint: 'um trecho achado pelos dois canais conta uma vez'
    },
    {
      label: 'Incluídos pelo mapa estrutural',
      kind: 'in',
      value: round.candidates.injected,
      hint: 'par de teste e arquivo testado que entrou sem ter casado'
    },
    { label: 'Eliminados pelo filtro de stack', kind: 'out', value: round.dropped.technology },
    {
      label: 'Eliminados pelo teto por arquivo',
      kind: 'out',
      value: round.dropped.perFile,
      hint: `no máximo ${perFile} trechos do mesmo arquivo`
    },
    {
      label: 'Fora do limite',
      kind: 'out',
      value: round.dropped.beyondLimit,
      hint: 'candidatos válidos depois do último lugar pedido'
    },
    { label: 'Devolvidos pela rodada', kind: 'total', value: round.returned }
  ];
}

/** Como ler a nota de um resultado, conforme o tipo de fusão. */
export function scoreReading(fusion: string): string {
  if (fusion === 'rounds') {
    return 'Nota final = soma da parcela de cada rodada em que o trecho apareceu. O que há dentro de cada rodada explica a posição dele nela, e não é parcela da nota final.';
  }
  return 'Nota final = (parcela do canal lexical + parcela do canal de símbolos + desempate por cobertura) × peso de teste × peso de comentário.';
}
