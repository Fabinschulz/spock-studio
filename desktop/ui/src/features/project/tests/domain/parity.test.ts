import pairsFixture from '@contracts/fixtures/engineering/modernization-pairs.json';
import parityDeclareFixture from '@contracts/fixtures/engineering/modernization-parity-declare.json';
import parityFixture from '@contracts/fixtures/engineering/modernization-parity.json';
import { describe, expect, it } from 'vitest';

import {
  PARITY_STATES,
  modernizationPairListSchema,
  modernizationParityDeclareSchema,
  modernizationParitySchema
} from '@/shared/schema';

import {
  PARITY_STATE,
  capabilityName,
  confidenceLabel,
  declarationRequest,
  declarationRows,
  declarationSentence,
  evidenceLine,
  groupByState,
  notComparedText,
  pairRequest,
  pairsOf,
  parityReach,
  parityStanding,
  reasonRequired,
  reasonText,
  screenWording,
  staleSidesText,
  sustainedByLabel,
  unauthorizedSide,
  validationLabel
} from '../../domain/parity';

const { parity } = modernizationParitySchema.parse(parityFixture);
const declared = modernizationParityDeclareSchema.parse(parityDeclareFixture);
const { pairs } = modernizationPairListSchema.parse(pairsFixture);
const [entrar, pedidos, clientes] = parity.items;
const help = parity.modernOnly[0]!;

describe('paridade · em que pé está o resultado', () => {
  it('só o casamento que vale para a revisão atual é "calculada"; o resto diz por que não há estados', () => {
    const absent = {
      ...parity,
      summary: null,
      items: [],
      matching: { ...parity.matching, state: 'absent', valid: false }
    };
    const stale = {
      ...absent,
      matching: { ...absent.matching, state: 'stale' },
      space: { ...parity.space, state: 'stale', valid: false, staleSides: ['legacy'] }
    };
    const unverified = { ...absent, matching: { ...absent.matching, state: 'unverified' } };

    expect(parityStanding(parity)).toBe('ready');
    expect(parityStanding(absent)).toBe('not_computed');
    expect(parityStanding(stale)).toBe('stale');
    expect(parityStanding(unverified)).toBe('unverified');
    expect(parityStanding({ ...parity, answered: false })).toBe('unanswered');
    expect(staleSidesText(stale)).toBe('Mudou o índice do projeto legado.');
    expect(staleSidesText({ ...stale, space: { ...stale.space, staleSides: ['legacy', 'modern'] } })).toBe(
      'Mudaram os índices dos projetos legado e moderno.'
    );
    expect(staleSidesText(parity)).toBeNull();
  });

  it('os estados fora do alcance saem dos pontos cegos do motor, não de uma lista fixa da tela', () => {
    expect(parityReach(parity)).toEqual({
      states: ['different_behavior', 'dependency_not_migrated', 'rule_not_identified'],
      validated: false
    });

    const observed = {
      ...parity,
      blindSpots: parity.blindSpots.filter((spot) => spot.kind !== 'behavior_not_observed')
    };
    expect(parityReach(observed)).toEqual({
      states: ['dependency_not_migrated', 'rule_not_identified'],
      validated: true
    });
    expect(parityReach({ ...parity, blindSpots: [] })).toEqual({ states: [], validated: true });
  });
});

describe('paridade · rótulos', () => {
  it('os nove estados têm nome e explicação, e "não implementado" não se pinta de erro', () => {
    expect(PARITY_STATES.map((state) => PARITY_STATE[state].label)).toEqual([
      'Implementado',
      'Parcialmente implementado',
      'Não implementado',
      'Comportamento diferente',
      'Substituído por outra solução',
      'Dependência não migrada',
      'Regra não identificada',
      'Necessita validação humana',
      'Não aplicável ao destino'
    ]);
    expect(PARITY_STATE.not_implemented.tone).toBe('neutral');
    expect(PARITY_STATE.not_implemented.hint).toContain('não achou correspondente');
  });

  it('a validação é qualificador ao lado do estado, e some onde o estado não afirma presença', () => {
    expect([entrar!.validation, clientes!.validation, 'validated' as const].map(validationLabel)).toEqual([
      'não validado',
      null,
      'validado'
    ]);
  });

  it('linha da decisão, classe de evidência e menor classe saem em palavras; o que a tela não conhece sai como veio', () => {
    expect(reasonText(entrar!.reason)).toBe('Um par no moderno sustenta a funcionalidade.');
    expect(reasonText('no_counterpart')).toBe('O casamento não achou correspondente no moderno.');
    expect(reasonText('linha_nova')).toBe('linha_nova');
    expect(['contract', 'none', 'nova'].map(sustainedByLabel)).toEqual([
      'Contrato (rota e chamadas externas)',
      'Nenhuma (sem correspondente)',
      'nova'
    ]);
    expect(['inferred', 'ambiguous', null, 'nova'].map(confidenceLabel)).toEqual([
      'Inferida',
      'Ambígua',
      'Nenhuma',
      'nova'
    ]);
    expect(notComparedText('calls_modern_empty')).toContain('do moderno não tem chamada externa própria');
  });

  it('a funcionalidade é escrita pela rota, com o verbo quando é endpoint, e pelo id quando não há rota', () => {
    expect(capabilityName(entrar!.capability)).toBe('/entrar');
    expect(capabilityName({ ...help, method: 'post', route: '/api/pedidos' })).toBe('POST /api/pedidos');
    expect(capabilityName({ ...help, route: null, path: null })).toBe(help.id);
  });

  it('a frase do motor troca "capacidade" por "funcionalidade", que é o nome da tela', () => {
    expect(screenWording('Nenhuma capacidade sai. As capacidades do projeto. Capacidade sem par.')).toBe(
      'Nenhuma funcionalidade sai. As funcionalidades do projeto. Funcionalidade sem par.'
    );
  });
});

describe('paridade · evidências', () => {
  it('cada evidência vira uma frase com a classe, as chamadas e o que ficou sem conferir', () => {
    const [route, calls] = pedidos!.counterparts[0]!.against.concat(pedidos!.counterparts[0]!.for);

    expect(evidenceLine(route!)).toEqual({
      text: 'Rota diferente: /pedidos no legado e /encomendas no moderno',
      confidence: 'Inferida',
      calls: [],
      notes: []
    });
    expect(evidenceLine(calls!)).toEqual({
      text: 'O mesmo conjunto de chamadas externas (3)',
      confidence: 'Inferida',
      calls: ['GET /api/pedidos', 'POST /api/pedidos', 'DELETE /api/pedidos/{}'],
      notes: ['1 comparada(s) só pelo caminho: o verbo não foi conferido.']
    });
    expect(evidenceLine({ ...calls!, finding: 'achado_novo', omitted: 2, verbUnknown: 0 })).toMatchObject({
      text: 'calls: achado_novo',
      notes: ['Mais 2 não listada(s).']
    });
  });

  it('agrupa por estado na ordem do relatório e não cria grupo vazio', () => {
    expect(groupByState(parity.items, PARITY_STATES).map((group) => [group.state, group.items.length])).toEqual([
      ['implemented', 2],
      ['needs_human_validation', 2]
    ]);
  });
});

describe('paridade · declarações', () => {
  it('confirmar e recusar levam o par; substituído e não aplicável levam só o legado e exigem motivo', () => {
    const pair = { legacy: pedidos!.capability, modern: help };

    expect(declarationRequest({ verdict: 'confirm', ...pair }, '  ')).toEqual({
      verdict: 'confirm',
      legacyCapabilityId: pedidos!.capability.id,
      modernCapabilityId: help.id,
      reason: null
    });
    expect(declarationRequest({ verdict: 'replaced', ...pair }, ' Virou painel. ')).toEqual({
      verdict: 'replaced',
      legacyCapabilityId: pedidos!.capability.id,
      modernCapabilityId: null,
      reason: 'Virou painel.'
    });
    expect((['confirm', 'refuse', 'replaced', 'not_applicable'] as const).map(reasonRequired)).toEqual([
      false,
      false,
      true,
      true
    ]);
    expect(declarationSentence({ verdict: 'refuse', ...pair })).toBe(
      '/pedidos (legado) não corresponde a /ajuda (moderno).'
    );
    expect(declarationSentence({ verdict: 'not_applicable', legacy: pedidos!.capability, modern: null })).toBe(
      '/pedidos (legado) não se aplica ao destino.'
    );
  });

  it('a lista diz o que cada declaração fez; a substituída aponta a nova e a órfã diz o lado que sumiu', () => {
    const rows = declarationRows(declared.declarations, {
      ...declared.parity,
      declarations: [
        { id: 'pdc-000000000002', effect: 'applied', missing: [] },
        { id: 'pdc-000000000003', effect: 'orphaned', missing: ['legacy'] }
      ]
    });

    expect(rows.map((row) => [row.declaration.id, row.legacy, row.modern, row.standing, row.orphaned])).toEqual([
      ['pdc-000000000003', '/relatorios', null, 'Órfã: a funcionalidade do legado não existe mais no índice', true],
      ['pdc-000000000002', '/pedidos', '/ajuda', 'Aplicada', false],
      ['pdc-000000000001', '/pedidos', '/ajuda', 'Substituída por pdc-000000000002', false]
    ]);
  });

  it('a funcionalidade que sumiu do relatório aparece pelo id com que foi declarada', () => {
    const [row] = declarationRows(declared.declarations.slice(0, 1), { ...declared.parity, items: [] });
    expect(row!.legacy).toBe('capability:entry_point:lib/app_router.dart#ep:page /relatorios');
  });
});

describe('paridade · par de modernização', () => {
  it('a tela mostra os pares em que o projeto aberto é um dos lados', () => {
    expect(pairsOf(pairs, 'p-000000000001')).toHaveLength(1);
    expect(pairsOf(pairs, 'p-000000000002')).toHaveLength(1);
    expect(pairsOf(pairs, 'p-000000000003')).toEqual([]);
  });

  it('o papel do projeto aberto decide quem vai como legado e quem vai como moderno', () => {
    expect(pairRequest('p-1', 'legacy', 'p-2')).toEqual({ legacyProjectId: 'p-1', modernProjectId: 'p-2' });
    expect(pairRequest('p-1', 'modern', 'p-2')).toEqual({ legacyProjectId: 'p-2', modernProjectId: 'p-1' });
  });

  it('diz qual lado saiu das pastas autorizadas', () => {
    const [pair] = pairs;
    expect(unauthorizedSide(pair!)).toBeNull();
    expect(unauthorizedSide({ ...pair!, modern: { ...pair!.modern, authorized: false } })).toBe('Loja Web (moderno)');
  });
});
