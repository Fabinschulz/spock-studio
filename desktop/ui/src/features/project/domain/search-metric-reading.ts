import type { MetricChange, MetricReference } from '@/shared/components';
import type { SearchEvalRun, SearchEvalRunSummary } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { formatUnit } from './search-evals';

/**
 * A leitura de cada métrica da medição pelo gabarito do projeto. Tudo o que está aqui é conta sobre o que o motor já
 * mediu ou definição da métrica. Não há faixa de "bom" ou "ruim": o Spock não tem base metodológica para dizê-la, porque
 * o número depende das perguntas que o time escreveu. A única classificação que existe é a variação contra uma medição
 * do mesmo gabarito, e a regra dela está no texto (veja `changeSince`).
 */

export interface MetricReadingText {
  reading: string;
  meaning: string;
  references: MetricReference[];
  limits: string;
}

type RunWithQuestions = Pick<SearchEvalRun, 'summary' | 'questions' | 'leakDepth'>;

const questionsOf = (count: number) => plural(count, 'pergunta', 'perguntas');

const atK = (run: RunWithQuestions, k: number) =>
  run.questions.map((question) => question.at.find((item) => item.k === k));

const NOT_THE_ANSWER = 'Mede se a busca chega aos arquivos que o time listou, não se a resposta final da IA ficou boa.';

export function recallReading(run: RunWithQuestions, k: number): MetricReadingText {
  const { summary } = run;
  const complete = atK(run, k).filter((item) => item !== undefined && item.recall >= 1).length;
  return {
    reading: `Em média, cada pergunta teve ${formatUnit(summary.at.find((item) => item.k === k)?.recall ?? 0)} dos arquivos esperados entre as ${k} primeiras posições. ${complete} de ${questionsOf(summary.questions)} tiveram todos.`,
    meaning: `Para cada pergunta, a parte dos arquivos esperados que apareceu entre as ${k} primeiras posições da lista. O número é a média dessas partes.`,
    references: [
      { at: '0,000', text: 'nenhum arquivo esperado apareceu, em nenhuma pergunta' },
      { at: '1,000', text: 'todos os esperados apareceram, em todas as perguntas' }
    ],
    limits: `${NOT_THE_ANSWER}`
  };
}

export function hitRateReading(run: RunWithQuestions, k: number): MetricReadingText {
  const { summary } = run;
  const at = summary.at.find((item) => item.k === k);
  return {
    reading: `${at?.hits ?? 0} de ${questionsOf(summary.questions)} tiveram ao menos um arquivo esperado entre as ${k} primeiras posições.`,
    meaning: `Em quantas perguntas a busca acertou pelo menos um dos arquivos esperados até a posição ${k}, sem importar quantos faltaram.`,
    references: [
      { at: '0,000', text: 'nenhuma pergunta teve acerto' },
      { at: '1,000', text: 'toda pergunta teve ao menos um acerto' }
    ],
    limits: `Um acerto basta para contar: uma pergunta com três arquivos esperados e um só achado conta como acerto. Para ver quantos faltaram, use o Recall.`
  };
}

export function mrrReading(run: RunWithQuestions): MetricReadingText {
  const { summary } = run;
  const first = run.questions.filter((question) => question.firstPosition === 1).length;
  return {
    reading: `O primeiro arquivo esperado ficou em 1º lugar em ${first} de ${questionsOf(summary.questions)}; algum esperado apareceu em ${summary.answered}.`,
    meaning:
      'Para cada pergunta, 1 dividido pela posição em que o primeiro arquivo esperado apareceu; o número é a média. Quanto mais perto do topo, mais perto de 1.',
    references: [
      { at: '1,000', text: 'o esperado é sempre o 1º da lista' },
      { at: '0,500', text: 'em uma pergunta, o esperado é o 2º' },
      { at: '0,333', text: 'em uma pergunta, o esperado é o 3º' },
      { at: '0,000', text: 'o esperado não apareceu' }
    ],
    limits: `Só olha o primeiro esperado de cada pergunta: não diz se os demais apareceram (para isso, o Recall).`
  };
}

export function precisionReading(run: RunWithQuestions, k: number): MetricReadingText {
  const { summary } = run;
  const at = summary.at.find((item) => item.k === k);
  return {
    reading: `Nas ${k} primeiras posições, em média ${formatUnit(at?.precision ?? 0)} dos resultados batem com o gabarito.`,
    meaning: `Dos ${k} primeiros resultados de cada pergunta, que proporção está no gabarito. O número é a média dessas proporções.`,
    references: [
      { at: '0,000', text: 'nenhum dos primeiros resultados bateu com o gabarito' },
      { at: '1,000', text: 'todos os primeiros resultados estavam no gabarito' }
    ],
    limits:
      'É um piso: o gabarito lista o que precisa aparecer, não tudo o que serve. Um arquivo certo que ninguém listou conta como errado. Não mede a resposta final da IA.'
  };
}

/**
 * Uma frase só para bater o olho: o que a medição mostrou com os números reais (acertos, vazios, vazamentos), sem inventar
 * faixa de "bom" ou "ruim". A leitura detalhada fica nos cartões.
 */
export function runGlanceSummary(run: RunWithQuestions, k: number): string {
  const { summary } = run;
  const at = summary.at.find((item) => item.k === k);
  const hits = at?.hits ?? 0;
  const parts = [
    `${hits} de ${questionsOf(summary.questions)} tiveram ao menos um arquivo esperado nas ${k} primeiras posições`,
    `Recall médio ${formatUnit(at?.recall ?? 0)}`,
    `Precision média ${formatUnit(at?.precision ?? 0)} (piso do gabarito)`
  ];
  if (summary.empty > 0) {
    parts.push(`${summary.empty} sem nenhum documento`);
  }
  if (summary.leaks > 0) {
    parts.push(`${summary.leaks} com vazamento nas ${run.leakDepth} primeiras posições`);
  }
  return `${parts.join('. ')}. ${NOT_THE_ANSWER}`;
}

/** A medição mais recente anterior a `run` feita com o mesmo gabarito: só com ele os números se comparam. */
export function previousComparable(
  run: Pick<SearchEvalRunSummary, 'id' | 'measuredAt' | 'datasetHash'>,
  runs: readonly SearchEvalRunSummary[]
): SearchEvalRunSummary | null {
  const older = runs
    .filter((item) => item.id !== run.id && item.datasetHash === run.datasetHash && item.measuredAt < run.measuredAt)
    .sort((a, b) => (a.measuredAt < b.measuredAt ? 1 : -1));
  return older[0] ?? null;
}

/**
 * A variação da média contra a medição anterior do mesmo gabarito. A régua é o peso de uma pergunta (1 ÷ N): mudar menos
 * do que isso é o que uma única pergunta faz com a média, então não vira "melhorou" nem "piorou". Subir é melhor para
 * todas as médias de 0 a 1 mostradas aqui.
 */
export function changeSince(current: number, previous: number, questions: number): MetricChange {
  const difference = current - previous;
  const oneQuestion = questions > 0 ? 1 / questions : 0;
  if (Math.abs(difference) < oneQuestion || difference === 0) {
    return {
      tone: 'neutral',
      text: `Sem mudança relevante desde a medição anterior (${formatUnit(previous)}): a diferença é menor que o peso de uma pergunta.`
    };
  }
  return difference > 0
    ? { tone: 'success', text: `Subiu ${formatUnit(difference)} desde a medição anterior (${formatUnit(previous)}).` }
    : { tone: 'danger', text: `Caiu ${formatUnit(-difference)} desde a medição anterior (${formatUnit(previous)}).` };
}
