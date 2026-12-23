import destinationFixture from '@contracts/fixtures/engineering/modernization-destination.json';
import { describe, expect, it } from 'vitest';

import { modernizationDestinationSchema } from '@/shared/schema';

import {
  OTHER,
  channelLabel,
  dayLabel,
  destinationDraftMissing,
  destinationRequest,
  emptyDestinationDraft,
  lineOptionLabel,
  policyNote,
  supportStatus,
  versionSupport,
  type DestinationDraft
} from '../../domain/destination';

const { destination } = modernizationDestinationSchema.parse(destinationFixture);
const [nextjs, node, flutter] = destination.current!.destination.versions;
const node24 = destination.previous[0]!.destination.versions[1]!;

const draft = (change: Partial<DestinationDraft>): DestinationDraft => ({ ...emptyDestinationDraft(), ...change });
const chosen = { technology: 'node', otherTechnology: '', line: '26', otherLine: '' };

describe('decisão do destino · rótulos', () => {
  it('o canal e o suporte saem em texto; o que o catálogo não sabe é "Sem dado"', () => {
    expect(['lts', 'sts', 'current', 'stable', 'preview', null].map(channelLabel)).toEqual([
      'LTS',
      'STS',
      'Linha atual',
      'Linha estável',
      'Pré-lançamento',
      'Sem dado'
    ]);
    expect(['active', 'maintenance', 'eol', 'preview', 'vendor', null].map((status) => supportStatus(status))).toEqual([
      { label: 'Suporte ativo', tone: 'success' },
      { label: 'Em manutenção', tone: 'warning' },
      { label: 'Sem suporte', tone: 'danger' },
      { label: 'Ainda não lançada', tone: 'warning' },
      { label: 'Depende do fornecedor', tone: 'neutral' },
      { label: 'Sem dado', tone: 'neutral' }
    ]);
  });

  it('fora do catálogo o suporte diz por que falta', () => {
    expect(versionSupport(node!).label).toBe('Suporte ativo');
    expect(versionSupport(flutter!).label).toBe('Sem dado (tecnologia fora do catálogo)');
    expect(versionSupport({ ...node!, catalog: 'line-unknown', status: null }).label).toBe(
      'Sem dado (linha fora do catálogo)'
    );
  });

  it('a recomendada do dia é dita em relação à candidata', () => {
    expect(policyNote(nextjs!)).toBe('16 (é a candidata)');
    expect(policyNote(node24)).toBe('26 (a candidata é outra)');
    expect(policyNote(flutter!)).toBe('Sem dado');
  });

  it('a data sai como dia, e a ausente como "Sem dado"', () => {
    expect(dayLabel('2029-04-30')).toBe('30/04/2029');
    expect(dayLabel('2026-11-19T16:11:00+00:00')).toBe('19/11/2026');
    expect(dayLabel(null)).toBe('Sem dado');
  });

  it('a opção de linha diz canal, suporte, fim do suporte e se é a recomendada hoje', () => {
    const technology = destination.options.technologies.find((item) => item.id === 'node')!;
    expect(technology.lines.map((line) => lineOptionLabel(technology, line))).toEqual([
      '27 · Pré-lançamento · Ainda não lançada · fim do suporte: 30/04/2030',
      '26 · LTS · Suporte ativo · fim do suporte: 30/04/2029 · recomendada hoje',
      '24 · LTS · Em manutenção · fim do suporte: 30/04/2028'
    ]);
  });
});

describe('decisão do destino · pedido', () => {
  it('sem tecnologia, linha e justificativa o pedido não vai', () => {
    expect(destinationDraftMissing(emptyDestinationDraft())).toEqual([
      'Escolha a tecnologia e a linha de cada versão candidata.',
      'Escreva a justificativa: a versão mais recente não é presumida.'
    ]);
    expect(destinationDraftMissing(draft({ versions: [chosen], rationale: '   ' }))).toEqual([
      'Escreva a justificativa: a versão mais recente não é presumida.'
    ]);
    expect(destinationDraftMissing(draft({ versions: [chosen], rationale: 'LTS até 2029.' }))).toEqual([]);
  });

  it('tecnologia repetida e alternativa sem motivo são apontadas', () => {
    const missing = destinationDraftMissing(
      draft({
        versions: [chosen, { ...chosen, line: '24' }],
        rationale: 'LTS.',
        discarded: [{ option: 'Angular 22', reason: ' ' }]
      })
    );
    expect(missing).toEqual(['Cada tecnologia aparece uma vez só.', 'Toda alternativa descartada leva o motivo.']);
  });

  it('o pedido leva só o que a pessoa escolheu ou escreveu, com o vazio como nulo', () => {
    const request = destinationRequest(
      draft({
        versions: [
          chosen,
          { technology: 'nextjs', otherTechnology: '', line: OTHER, otherLine: ' 17 ' },
          { technology: OTHER, otherTechnology: ' Flutter ', line: '', otherLine: '3.35' }
        ],
        rationale: ' LTS até 2029. ',
        database: ' PostgreSQL 16 ',
        discarded: [{ option: ' Angular 22 ', reason: ' Ninguém conhece. ' }],
        projectId: 'p-000000000002'
      })
    );
    expect(request).toEqual({
      versions: [
        { technology: 'node', version: '26' },
        { technology: 'nextjs', version: '17' },
        { technology: 'Flutter', version: '3.35' }
      ],
      rationale: 'LTS até 2029.',
      constraints: { database: 'PostgreSQL 16', hosting: null, pipeline: null },
      discarded: [{ option: 'Angular 22', reason: 'Ninguém conhece.' }],
      destinationProjectId: 'p-000000000002'
    });
    expect(JSON.stringify(request)).not.toMatch(/eol|status|channel/);
  });
});
