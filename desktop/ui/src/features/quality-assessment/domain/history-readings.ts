import type { MetricChange, MetricReference } from '@/shared/components';
import type { AssessmentHistory } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { rateLabel } from './labels';

type Scenarios = AssessmentHistory['counts']['scenarios'];

export interface HistoryReadingText {
  reading: string;
  meaning: string;
  references: MetricReference[];
  limits: string;
}

/** Passaram ÷ (passaram + falharam + sem conclusão). Bloqueados e não rodados ficam de fora, como a fórmula do motor. */
export function aggregatePassRate(scenarios: Scenarios): number | null {
  const base = scenarios.passed + scenarios.failed + scenarios.inconclusive;
  if (base === 0) return null;
  return scenarios.passed / base;
}

export function historyGlanceSummary(history: AssessmentHistory): string {
  const { counts, coverage } = history;
  const parts = [
    `${plural(counts.open, 'avaliação aberta', 'avaliações abertas')}`,
    `na última execução de cada uma, ${counts.scenarios.passed} passaram e ${counts.scenarios.failed} falharam`
  ];
  if (coverage) {
    const { summary } = coverage;
    parts.push(
      summary.rate === null
        ? 'cobertura do mapa sem base'
        : `cobertura do mapa ${rateLabel(summary.rate)} (${summary.covered} de ${summary.total} itens)`
    );
  } else {
    parts.push('ainda sem mapa de cobertura neste projeto');
  }
  return `${parts.join('; ')}.`;
}

export function passRateReading(history: AssessmentHistory): HistoryReadingText {
  const rate = aggregatePassRate(history.counts.scenarios);
  const { scenarios } = history.counts;
  return {
    reading:
      rate === null
        ? 'Ainda não há cenários que entrem na taxa (só bloqueados ou não rodados).'
        : `Taxa ${rateLabel(rate)}: ${scenarios.passed} passaram entre os ${scenarios.passed + scenarios.failed + scenarios.inconclusive} que contam.`,
    meaning:
      'Proporção de cenários que passaram entre os que chegaram a um desfecho (passou, falhou ou sem conclusão), na última execução de cada avaliação.',
    references: [
      { at: '0%', text: 'nenhum cenário contado passou' },
      { at: '100%', text: 'todos os cenários contados passaram' }
    ],
    limits:
      'Bloqueados e não rodados têm coluna própria e não entram na taxa. Não é uma nota única do produto: vale só para estas avaliações e este gabarito de cenários.'
  };
}

export function scenariosReading(history: AssessmentHistory): HistoryReadingText {
  const { scenarios } = history.counts;
  return {
    reading: `${scenarios.passed} passaram, ${scenarios.failed} falharam, ${scenarios.blocked} bloqueados, ${scenarios.inconclusive} sem conclusão, ${scenarios.notRun} não rodaram.`,
    meaning:
      'Contagem da última execução gravada de cada avaliação. Apagar uma avaliação tira os cenários dela desta conta.',
    references: [],
    limits: 'Não soma execuções antigas: só a última de cada avaliação.'
  };
}

export function coverageReading(history: AssessmentHistory): HistoryReadingText {
  const coverage = history.coverage;
  if (!coverage) {
    return {
      reading: 'Ainda não há mapa de cobertura neste projeto.',
      meaning: 'A cobertura vem da avaliação de referência com o mapa de rotas lido.',
      references: [],
      limits: 'Sem mapa, não há taxa de cobertura para mostrar.'
    };
  }
  const { summary } = coverage;
  return {
    reading:
      summary.rate === null
        ? `Mapa com ${summary.total} itens, mas ainda sem base para a taxa.`
        : `${rateLabel(summary.rate)} do mapa coberto (${summary.covered} de ${summary.total} itens).`,
    meaning: coverage.formula || 'Itens do mapa com cenário que cobre o caminho.',
    references: [
      { at: '0%', text: 'nenhum item do mapa está coberto' },
      { at: '100%', text: 'todos os itens do mapa estão cobertos' }
    ],
    limits:
      coverage.limitations[0] ??
      'Se o plano da última execução não for o que rodou, a cobertura pode zerar. Não é uma pontuação de risco única.'
  };
}

export function trendReading(history: AssessmentHistory): HistoryReadingText {
  const { trend, trendMinimum } = history;
  if (trend.length < trendMinimum) {
    return {
      reading: `Ainda há ${trend.length} de ${trendMinimum} execuções terminadas para o gráfico de tendência.`,
      meaning: 'A tendência lista execuções terminadas, da mais antiga à mais nova, com a taxa de cada uma.',
      references: [],
      limits: `O gráfico só aparece com ${trendMinimum} execuções (regra do motor).`
    };
  }
  const first = trend[0]!;
  const last = trend[trend.length - 1]!;
  return {
    reading: `De ${rateLabel(first.rate)} na primeira execução terminada a ${rateLabel(last.rate)} na mais recente (${trend.length} pontos).`,
    meaning: 'Sequência das taxas de aprovação das execuções terminadas, na ordem do tempo.',
    references: [],
    limits: 'Compara execuções ao longo do tempo; não inventa meta nem faixa de bom ou ruim.'
  };
}

/** Variação da taxa agregada entre o primeiro e o último ponto da tendência, quando há pontos suficientes. */
export function trendPassRateChange(history: AssessmentHistory): MetricChange | undefined {
  const { trend, trendMinimum } = history;
  if (trend.length < 2 || trend.length < trendMinimum) return undefined;
  const first = trend[0]!.rate;
  const last = trend[trend.length - 1]!.rate;
  if (first === null || last === null) return undefined;
  const difference = last - first;
  if (Math.abs(difference) < 0.005) {
    return {
      tone: 'neutral',
      text: `Sem mudança relevante desde a primeira execução da tendência (${rateLabel(first)}).`
    };
  }
  return difference > 0
    ? { tone: 'success', text: `Subiu de ${rateLabel(first)} para ${rateLabel(last)} ao longo da tendência.` }
    : { tone: 'danger', text: `Caiu de ${rateLabel(first)} para ${rateLabel(last)} ao longo da tendência.` };
}
