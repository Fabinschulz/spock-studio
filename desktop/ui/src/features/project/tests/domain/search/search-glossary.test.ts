import executionFixture from '@contracts/fixtures/engineering/search-execution.json';
import { describe, expect, it } from 'vitest';

import { searchExecutionResultEnvelopeSchema } from '@/shared/schema';

import { availabilityInfo, METRIC_TOPICS, SEARCH_FACTS, SEARCH_GLOSSARY } from '../../../domain/search/search-glossary';

const topic = (id: string) => METRIC_TOPICS.find((entry) => entry.id === id)!;
const everything = (id: string) => {
  const entry = topic(id);
  return [entry.summary, ...entry.points, ...(entry.formulas ?? []).map((formula) => formula.text), entry.spock].join(
    ' '
  );
};

describe('Entenda as métricas · conteúdo', () => {
  it('as constantes que o texto cita são as que o índice de verdade usou na busca gravada', () => {
    const { execution } = searchExecutionResultEnvelopeSchema.parse(executionFixture);
    const parameters = execution.trace!.parameters;

    expect(SEARCH_FACTS).toEqual({
      rrfK: parameters.rrfK,
      candidatesPerChannel: parameters.candidatesPerChannel,
      perFile: parameters.perFile,
      bm25BodyWeight: parameters.bm25Weights.body,
      bm25TermsWeight: parameters.bm25Weights.terms,
      coverageWeight: parameters.coverageWeight,
      testWeight: parameters.testWeight,
      commentWeight: parameters.commentWeight
    });
    // A parcela do 1º lugar que o texto do RRF mostra é a que o rastro traz para o 1º lugar do canal lexical.
    const lexical = execution.trace!.results[0]!.passes[0]!.lexical!;
    expect(lexical.rank).toBe(1);
    expect(everything('rrf')).toContain(
      `1 ÷ 61 ≈ ${lexical.rrf.toLocaleString('pt-BR', { minimumFractionDigits: 6, maximumFractionDigits: 6 })}`
    );
  });

  it('cobre os sete conceitos pedidos e o Hit Rate, cada um com resumo, pontos e o que o Spock faz', () => {
    expect(METRIC_TOPICS.map((entry) => entry.id)).toEqual([
      'similarity',
      'bm25',
      'rrf',
      'recall',
      'precision',
      'hitRate',
      'mrr',
      'ndcg'
    ]);
    for (const entry of METRIC_TOPICS) {
      expect(entry.summary.length).toBeGreaterThan(40);
      expect(entry.points.length).toBeGreaterThan(0);
      expect(entry.spock.length).toBeGreaterThan(40);
    }
  });

  it('o BM25 é explicado com o sinal que o FTS5 devolve, sem inverter', () => {
    const text = everything('bm25');
    expect(text).toContain('negativo, e quanto menor, melhor');
    expect(text).toContain('sem inverter');
    expect(text).toContain('-1 × Σ');
    expect(text).toContain('quem entra na nota final é essa posição, pelo RRF');
  });

  it('o RRF traz a fórmula, o k do Spock e diz que a nota não é percentual nem similaridade', () => {
    const text = everything('rrf');
    expect(text).toContain('RRF(d) = Σ 1 ÷ (k + posição de d no ranking r)');
    expect(text).toContain('k = 60');
    expect(text).toContain('não é percentual nem probabilidade');
    expect(text).toContain('não mede significado');
    expect(text).toContain('duas fusões');
  });

  it('similaridade não é tratada como probabilidade, percentual nem precisão', () => {
    const text = everything('similarity');
    expect(text).toContain('não é probabilidade nem percentual');
    expect(text).toContain('não garante que o trecho responde à pergunta');
    expect(text).toContain('sem embeddings nem busca vetorial');
    expect(everything('precision')).toContain('Uma nota alta de busca não é precisão');
  });

  it('as métricas de qualidade só se apresentam como disponíveis com o gabarito do projeto', () => {
    for (const id of ['recall', 'hitRate', 'mrr', 'precision', 'ndcg']) {
      expect(topic(id).availability).toBe('projectAnswerKey');
    }
    for (const id of ['recall', 'hitRate', 'mrr']) {
      expect(topic(id).spock).toContain('só existe quando o time escreve o gabarito');
      expect(topic(id).spock).toContain('Sem gabarito, esta tela não mostra este número');
    }
    expect(availabilityInfo('concept')).toBeNull();
    expect(availabilityInfo('projectAnswerKey')?.label).toBe('Só com gabarito do projeto');
  });

  it('Precision e NDCG do projeto são apresentados como piso, e o NDCG como binário', () => {
    for (const id of ['precision', 'ndcg']) {
      expect(topic(id).spock).toContain('o número é um piso');
      expect(topic(id).spock).toContain('só na medição do gabarito do projeto');
    }
    expect(topic('ndcg').spock).toContain('rel(i) vale 1 ou 0');
    expect(topic('precision').spock).toContain('Divide sempre por K');
  });

  it('os exemplos fecham a conta que mostram', () => {
    expect(topic('recall').example).toContain('4 ÷ 10 = 0,4');
    expect(topic('precision').example).toContain('4 ÷ 5 = 0,8');
    expect(topic('hitRate').example).toContain('7 ÷ 10 = 0,7');
    expect(topic('mrr').example).toContain('(1 + 0,5 + 0,25) ÷ 3 ≈ 0,58');
    expect((1 + 0.5 + 0.25) / 3).toBeCloseTo(0.58, 2);
    // Só os conceitos com conta de exemplo têm exemplo: BM25 e RRF usam os números da própria busca.
    expect(topic('bm25').example).toBeUndefined();
    expect(topic('rrf').example).toBeUndefined();
  });

  it('o glossário tem os dezoito termos pedidos, sem repetição e com explicação curta', () => {
    const terms = SEARCH_GLOSSARY.map((entry) => entry.term);
    for (const wanted of [
      'Busca lexical',
      'Tokenização',
      'Indexação',
      'Corpus',
      'Term Frequency',
      'Inverse Document Frequency',
      'BM25',
      'FTS5',
      'Ranking',
      'Score',
      'Recall',
      'Precision',
      'MRR',
      'NDCG',
      'RRF',
      'Deduplicação',
      'Candidate Retrieval',
      'Reranking'
    ]) {
      expect(terms.some((term) => term.startsWith(wanted))).toBe(true);
    }
    expect(terms).toHaveLength(18);
    expect(new Set(terms).size).toBe(18);
    for (const entry of SEARCH_GLOSSARY) {
      expect(entry.short.length).toBeGreaterThan(20);
      expect(entry.short.length).toBeLessThan(220);
    }
  });

  it('o glossário diz o que o Spock não faz: reranking por modelo e busca vetorial', () => {
    const detail = (term: string) => SEARCH_GLOSSARY.find((entry) => entry.term === term)!.detail!;
    expect(detail('Reranking')).toContain('não usa modelo de reranking');
    expect(detail('Busca lexical')).toContain('não há embeddings nem busca vetorial');
    expect(detail('Deduplicação')).toContain('no máximo 2 trechos');
    expect(detail('Candidate Retrieval')).toContain('até 50 trechos por rodada');
  });
});
