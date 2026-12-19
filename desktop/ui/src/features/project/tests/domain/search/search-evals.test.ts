import datasetFixture from '@contracts/fixtures/engineering/search-evals-dataset.json';
import runFixture from '@contracts/fixtures/engineering/search-evals-run.json';
import { describe, expect, it } from 'vitest';

import { searchEvalDatasetResultSchema, searchEvalRunResultSchema } from '@/shared/schema';

import {
  DATASET_EXAMPLE,
  DATASET_SCHEMA,
  evalTypeLabel,
  formatSum,
  formatUnit,
  headlineAt,
  hitRateHint,
  mrrHint,
  positionLabel,
  questionRows,
  recallHint,
  runScope,
  sameDataset,
  shortHash,
  weightNote
} from '../../../domain/search/search-evals';

// A medição e o gabarito são os que o motor de verdade devolveu no teste de contrato.
const { run } = searchEvalRunResultSchema.parse(runFixture);
const { dataset } = searchEvalDatasetResultSchema.parse(datasetFixture);

describe('exibição da medição do gabarito', () => {
  it('as médias saem como decimal de três casas, sem percentual', () => {
    expect(formatUnit(0.6667)).toBe('0,667');
    expect(formatUnit(1)).toBe('1,000');
    expect(formatUnit(0)).toBe('0,000');
    expect(formatUnit(0.6667)).not.toContain('%');
    expect(formatSum(2)).toBe('2');
    expect(formatSum(1.5)).toBe('1,5');
  });

  it('o destaque é o maior K medido', () => {
    expect(headlineAt(run.summary)?.k).toBe(5);
    expect(headlineAt({ ...run.summary, at: [] })).toBeNull();
  });

  it('o Recall diz a média e, como outra conta, a soma dos arquivos', () => {
    const text = recallHint(headlineAt(run.summary)!, run.summary);
    expect(text).toContain('Média das perguntas: 2 ÷ 3.');
    expect(text).toContain('3 de 4 arquivos esperados apareceram até a posição 5');
    expect(text).toContain('essa é outra conta');
  });

  it('o Hit Rate e o MRR levam numerador e denominador', () => {
    expect(hitRateHint(headlineAt(run.summary)!, run.summary)).toBe(
      '2 de 3 perguntas com ao menos um arquivo esperado até a posição 5.'
    );
    expect(mrrHint(run.summary)).toBe(
      'Soma de 1 ÷ posição do primeiro esperado: 2 ÷ 3. Algum esperado apareceu em 2 de 3 perguntas.'
    );
  });

  it('o peso de cada pergunta é dito, para ninguém ler três perguntas como "a busca"', () => {
    expect(weightNote(run.summary)).toContain('São 3 perguntas: cada uma pesa 0,333 em cada média.');
    expect(weightNote(run.summary)).toContain('não para a busca em geral');
    expect(weightNote({ ...run.summary, questions: 0 })).toBe('A medição não tem perguntas.');
  });

  it('o texto da pergunta só aparece quando o gabarito de agora é o da medição', () => {
    expect(sameDataset(run, dataset)).toBe(true);
    const rows = questionRows(run, dataset);
    expect(rows.map((row) => row.text)).toEqual([
      'onde o romaneio de despacho é consolidado',
      'qual é a tabela padrão de frete',
      'xilofone zarabatana'
    ]);
    expect(rows[1]!.rejects).toEqual(['src/Loja/Pedidos/Fechamento.cs']);
    expect(rows[0]!.rejects).toEqual([]);

    const changed = { ...dataset, hash: 'f'.repeat(64) };
    expect(sameDataset(run, changed)).toBe(false);
    expect(questionRows(run, changed).every((row) => row.text === null && row.rejects === null)).toBe(true);
    expect(sameDataset(run, { ...dataset, hash: null })).toBe(false);
  });

  it('rótulos, posição e escopo', () => {
    expect(evalTypeLabel('convention')).toBe('Convenção');
    expect(evalTypeLabel('novo-tipo')).toBe('novo-tipo');
    expect(positionLabel(2)).toBe('2ª');
    expect(positionLabel(0)).toBe('não apareceu');
    expect(shortHash(run.datasetHash)).toHaveLength(8);
    expect(runScope(run)).toBe('3 perguntas, até 10 trechos por busca, sem filtro de stack.');
    expect(runScope({ ...run, stacks: ['dotnet', 'react'] })).toContain('filtro de stack dotnet, react');
  });

  it('o exemplo do arquivo está no formato que o motor confere', () => {
    const example = JSON.parse(DATASET_EXAMPLE) as { schema: string; cases: { type: string; expect: string[] }[] };
    expect(example.schema).toBe(DATASET_SCHEMA);
    expect(example.schema).toBe(dataset.schema);
    expect(dataset.types).toContain(example.cases[0]!.type);
    expect(example.cases[0]!.expect.length).toBeGreaterThan(0);
  });
});
