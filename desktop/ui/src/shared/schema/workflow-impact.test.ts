import { describe, expect, it } from 'vitest';

import comCiclo from '@contracts/fixtures/intelligence/valid/ai.impact.ack.v1--com-ciclo-e-fronteira.json';
import completa from '@contracts/fixtures/intelligence/valid/ai.impact.ack.v1--completa.json';
import falhou from '@contracts/fixtures/intelligence/valid/ai.impact.ack.v1--falhou.json';
import mapaVazio from '@contracts/fixtures/intelligence/valid/ai.impact.ack.v1--mapa-vazio.json';
import recusada from '@contracts/fixtures/intelligence/valid/ai.impact.ack.v1--recusada.json';
import semModelo from '@contracts/fixtures/intelligence/valid/ai.impact.ack.v1--sem-modelo.json';

import { changeImpactAckSchema } from './workflow';

describe('changeImpactAckSchema', () => {
  it('lê o resultado completo, com a explicação do modelo, as regras das faixas e os pontos cegos', () => {
    const ack = changeImpactAckSchema.parse(completa);

    expect(ack.status).toBe('completed');
    if (ack.status !== 'completed') return;
    expect(ack.graph.dependents.items.length).toBeGreaterThan(0);
    expect(ack.attention.rules.bands.map((item) => item.band)).toEqual(['alta atenção', 'média', 'baixa']);
    expect(ack.blindSpots.length).toBeGreaterThan(0);
    expect(ack.narrative.source).toBe('model');
  });

  it('lê o resultado sem modelo: sem narrativa e com o aviso', () => {
    const ack = changeImpactAckSchema.parse(semModelo);

    if (ack.status !== 'completed_with_limitations') throw new Error('status inesperado');
    expect(ack.narrative).toMatchObject({ source: 'none', summary: null, lookFirst: [] });
    expect(ack.limitations.map((item) => item.code)).toContain('IMPACT_NO_MODEL');
  });

  it('lê o mapa vazio, o ciclo com a fronteira, a falha e a recusa', () => {
    expect(changeImpactAckSchema.parse(mapaVazio).status).toBe('completed_with_limitations');
    expect(changeImpactAckSchema.parse(comCiclo).status).toBe('completed_with_limitations');
    expect(changeImpactAckSchema.parse(falhou)).toMatchObject({ status: 'failed', failure: 'IMPACT_NO_SEEDS' });
    expect(changeImpactAckSchema.parse(recusada)).toMatchObject({ status: 'rejected', field: 'change' });
  });

  it('um resultado concluído sem pontos cegos não vale', () => {
    expect(changeImpactAckSchema.safeParse({ ...completa, blindSpots: [] }).success).toBe(false);
  });

  it('uma faixa de atenção fora do vocabulário não vale, e uma força nova vira a mais fraca', () => {
    const band = structuredClone(completa);
    band.attention.order[0]!.band = 'crítica';
    expect(changeImpactAckSchema.safeParse(band).success).toBe(false);

    const strength = structuredClone(completa);
    strength.graph.dependents.items[0]!.strength = 'certain';
    const parsed = changeImpactAckSchema.parse(strength);
    if (parsed.status !== 'completed') throw new Error('status inesperado');
    expect(parsed.graph.dependents.items[0]!.strength).toBe('possible');
  });

  it('nenhum campo do resultado é probabilidade ou nota', () => {
    const names = JSON.stringify(Object.keys(changeImpactAckSchema.parse(completa))).toLowerCase();

    expect(names).not.toMatch(/probab|score|percent|nota/);
  });
});
