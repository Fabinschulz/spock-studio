import usageFixture from '@contracts/fixtures/runs/run-usage.json';
import { describe, expect, it } from 'vitest';

import { runUsageSchema } from '@/shared/schema';

import { modelRows, projectRows, sortByTokens } from '../../domain/usage-rows';

const usage = runUsageSchema.parse(usageFixture);

describe('linhas do uso de modelos', () => {
  it('ordena do que mais gastou ao que menos, e o empate fica na ordem original', () => {
    const items = [
      { id: 'a', inputTokens: 10, outputTokens: 0 },
      { id: 'b', inputTokens: 50, outputTokens: 50 },
      { id: 'c', inputTokens: 100, outputTokens: 0 }
    ];

    expect(sortByTokens(items).map((item) => item.id)).toEqual(['b', 'c', 'a']);
    expect(items.map((item) => item.id)).toEqual(['a', 'b', 'c']);
  });

  it('as linhas por modelo trazem provedor, finalidades e a parte de cada um, e o sem registro fica nomeado', () => {
    const rows = modelRows(usage.byModel);

    expect(rows.map((row) => row.name)).toEqual(['Modelo não registrado', 'gpt-4o-mini', 'claude-sonnet-5-5']);
    expect(rows[1]).toMatchObject({
      provider: 'OpenAI',
      purposes: 'Assistente gerencial, Fluxos de engenharia',
      calls: 3,
      inputTokens: 1700,
      outputTokens: 400
    });
    expect(rows[0]).toMatchObject({ provider: null, purposes: 'Não registrada', percent: 71 });
    expect(rows.reduce((sum, row) => sum + row.percent, 0)).toBeGreaterThanOrEqual(99);
  });

  it('as linhas por projeto usam o id como chave, porque dois projetos podem ter o mesmo nome', () => {
    const rows = projectRows(usage.byProject);

    expect(rows.map((row) => row.name)).toEqual(['app', 'app']);
    expect(new Set(rows.map((row) => row.key)).size).toBe(2);
    expect(rows[0]!.key).toBe('p-000000000002');
  });

  it('cada projeto diz os modelos que consumiu, do maior para o menor', () => {
    const [first, second] = projectRows(usage.byProject);

    expect(first!.models).toBe('Modelo não registrado: 5.900 tokens · gpt-4o-mini: 1.200 tokens');
    expect(second!.models).toBe('gpt-4o-mini: 2.100 tokens · claude-sonnet-5-5: 350 tokens');
  });

  it('a parte dos projetos é sobre a soma deles e fecha em 100%', () => {
    const rows = projectRows(usage.byProject);

    expect(rows.map((row) => row.percent)).toEqual([74, 26]);
  });

  it('sem uso, não há linha', () => {
    expect(modelRows([])).toEqual([]);
    expect(projectRows([])).toEqual([]);
  });
});
