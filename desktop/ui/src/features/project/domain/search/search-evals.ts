import type {
  SearchEvalDataset,
  SearchEvalQuestion,
  SearchEvalRun,
  SearchEvalRunSummary,
  SearchEvalSummary
} from '@/shared/schema';
import { plural } from '@/shared/utils';

/**
 * As contas de exibição da medição do gabarito do projeto. A definição de cada métrica está em
 * docs/search-intelligence/METRICAS.md §2.5; aqui nada é recalculado: a tela mostra o que o motor mediu, com o que entrou
 * em cada conta ao lado.
 */

export const DATASET_SCHEMA = 'rag.ide-questions.external.v1';

/** Uma média de 0 a 1 com três casas: "0,667". Nunca com "%": é média de frações por pergunta, não uma parte de um todo. */
export const formatUnit = (value: number): string =>
  value.toLocaleString('pt-BR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });

/** A soma que entra numa média, sem zeros sobrando: "2", "1,5", "0,8333". */
export const formatSum = (value: number): string => value.toLocaleString('pt-BR', { maximumFractionDigits: 4 });

/** Os 8 primeiros caracteres do hash do gabarito: o bastante para ver, na tela, se duas medições usaram o mesmo arquivo. */
export const shortHash = (hash: string): string => hash.slice(0, 8);

const TYPE_LABEL: Record<string, string> = {
  structure: 'Estrutura',
  impact: 'Impacto',
  history: 'Histórico',
  decision: 'Decisão',
  convention: 'Convenção'
};
export const evalTypeLabel = (type: string): string => TYPE_LABEL[type] ?? type;

export const positionLabel = (position: number): string => (position > 0 ? `${position}ª` : 'não apareceu');

type SummaryAtK = SearchEvalSummary['at'][number];

/** O maior K medido: é o que os cartões destacam. Nulo se a medição veio sem nenhum K. */
export function headlineAt(summary: SearchEvalSummary): SummaryAtK | null {
  return summary.at.reduce<SummaryAtK | null>((best, item) => (best === null || item.k > best.k ? item : best), null);
}

const questionsOf = (count: number): string => plural(count, 'pergunta', 'perguntas');

/** Recall@K é a média das perguntas. A soma dos arquivos é outra conta, e o texto diz isso em vez de juntar as duas. */
export function recallHint(at: SummaryAtK, summary: SearchEvalSummary): string {
  return `Média das perguntas: ${formatSum(at.recallSum)} ÷ ${summary.questions}. Somando todas as perguntas, ${at.expectedFound} de ${summary.expected} arquivos esperados apareceram até a posição ${at.k}; essa é outra conta.`;
}

export function hitRateHint(at: SummaryAtK, summary: SearchEvalSummary): string {
  return `${at.hits} de ${questionsOf(summary.questions)} com ao menos um arquivo esperado até a posição ${at.k}.`;
}

export function mrrHint(summary: SearchEvalSummary): string {
  return `Soma de 1 ÷ posição do primeiro esperado: ${formatSum(summary.reciprocalSum)} ÷ ${summary.questions}. Algum esperado apareceu em ${summary.answered} de ${questionsOf(summary.questions)}.`;
}

export function precisionHint(at: SummaryAtK, summary: SearchEvalSummary): string {
  return `Média das perguntas: dos ${at.k} primeiros resultados, que proporção está no gabarito. Divide sempre por ${at.k}, mesmo quando a busca entregou menos. São ${questionsOf(summary.questions)}.`;
}

/** Com poucas perguntas, uma só muda muito a média: o texto diz quanto cada uma pesa. */
export function weightNote(summary: SearchEvalSummary): string {
  if (summary.questions === 0) return 'A medição não tem perguntas.';
  return `São ${questionsOf(summary.questions)}: cada uma pesa ${formatUnit(1 / summary.questions)} em cada média. Os números valem para estas perguntas, não para a busca em geral.`;
}

/** O gabarito de agora é o mesmo arquivo que a medição usou. Só então os números se comparam e o texto das perguntas é o certo. */
export function sameDataset(run: Pick<SearchEvalRunSummary, 'datasetHash'>, dataset: SearchEvalDataset): boolean {
  return dataset.hash !== null && dataset.hash === run.datasetHash;
}

export interface EvalQuestionRow {
  question: SearchEvalQuestion;
  /** O texto da pergunta, lido do gabarito de agora. Nulo quando o gabarito mudou depois da medição: o registro não guarda o texto. */
  text: string | null;
  /** Os arquivos recusados da pergunta, quando o gabarito de agora é o da medição. */
  rejects: readonly string[] | null;
}

export function questionRows(run: SearchEvalRun, dataset: SearchEvalDataset): EvalQuestionRow[] {
  const same = dataset.state === 'valid' && sameDataset(run, dataset);
  const byId = new Map(same ? dataset.cases.map((item) => [item.id, item]) : []);
  return run.questions.map((question) => {
    const source = byId.get(question.id);
    return { question, text: source?.question ?? null, rejects: source?.reject ?? null };
  });
}

/** O que a medição usou, em uma frase: é o que diz com o que ela pode ser comparada. */
export function runScope(run: SearchEvalRunSummary): string {
  const stacks = run.stacks.length > 0 ? `filtro de stack ${run.stacks.join(', ')}` : 'sem filtro de stack';
  return `${questionsOf(run.summary.questions)}, até ${run.limit} trechos por busca, ${stacks}.`;
}

/** Um exemplo mínimo do arquivo, para quem vai criar o gabarito. Os caminhos são de exemplo, e o texto diz isso. */
export const DATASET_EXAMPLE = JSON.stringify(
  {
    schema: DATASET_SCHEMA,
    description: 'Perguntas que a busca deste projeto precisa responder.',
    project: { name: 'nome-do-projeto' },
    cases: [
      {
        id: 'calculo-do-frete',
        type: 'structure',
        question: 'Onde o frete do pedido é calculado?',
        expect: ['src/Pedidos/Frete.cs'],
        reject: ['src/Legado/FreteAntigo.cs']
      }
    ]
  },
  null,
  2
);
