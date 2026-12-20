import { beforeEach, describe, expect, it, vi } from 'vitest';

import {
  legendCounts,
  lineStyle,
  nodeMark,
  nodeTone,
  overCeiling,
  SCENE_LIMITS,
  sceneDepths
} from '../../../../domain/brain/brain-scene';
import { indexGraph } from '../../../../domain/brain/brain-graph';
import { nodeIds, type BrainNode } from '../../../../domain/brain/brain-model';
import { brain } from '../../../support/brain-test-data';
import { parseCssColor, readPalette } from '../../../../components/brain/render/brain-palette';
import { canvasSupported, resetCanvasSupport } from '../../../../components/brain/render/canvas-support';

describe('cor dos tokens', () => {
  it('lê rgb, rgba, color(srgb) e hex como o navegador os devolve', () => {
    expect(parseCssColor('rgb(255, 0, 16)')).toBe(0xff0010);
    expect(parseCssColor('rgba(10 20 30 / 0.5)')).toBe(0x0a141e);
    expect(parseCssColor('color(srgb 1 0.5 0)')).toBe(0xff8000);
    expect(parseCssColor('#38bdf8')).toBe(0x38bdf8);
  });

  it('outro espaço de cor não é adivinhado', () => {
    expect(parseCssColor('oklch(0.7 0.1 200)')).toBeNull();
    expect(parseCssColor('')).toBeNull();
  });

  it('em cores forçadas pede ao navegador as cores de sistema pelo nome, não as variáveis do produto', () => {
    const host = document.createElement('div');
    document.body.appendChild(host);
    const asked: string[] = [];
    const style = vi.spyOn(window, 'getComputedStyle').mockImplementation((element) => {
      asked.push((element as HTMLElement).style.color);
      return { color: 'rgb(1, 2, 3)' } as CSSStyleDeclaration;
    });

    const palette = readPalette(host, true);

    expect(asked.map((value) => value.toLowerCase())).toEqual(
      ['Canvas', 'CanvasText', 'CanvasText', 'Highlight', 'CanvasText', 'CanvasText', 'CanvasText'].map((value) =>
        value.toLowerCase()
      )
    );
    expect(asked.some((value) => value.includes('var('))).toBe(false);
    expect(palette.accent).toBe(0x010203);
    style.mockRestore();
    host.remove();
  });

  it('um token que o navegador não resolve cai na cor de reserva, e a leitura não deixa lixo no elemento', () => {
    const host = document.createElement('div');
    document.body.appendChild(host);

    const palette = readPalette(host);

    expect(Object.values(palette).every((value) => Number.isInteger(value))).toBe(true);
    expect(host.childElementCount).toBe(0);
    host.remove();
  });
});

describe('canvas', () => {
  beforeEach(resetCanvasSupport);

  it('sem contexto (jsdom), diz que não há e guarda a resposta', () => {
    const create = vi.spyOn(document, 'createElement');
    expect(canvasSupported()).toBe(false);
    expect(canvasSupported()).toBe(false);
    expect(create.mock.calls.filter(([tag]) => tag === 'canvas')).toHaveLength(1);
    create.mockRestore();
  });

  it('com contexto, diz que há', () => {
    const spy = vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(() => ({}) as RenderingContext);

    expect(canvasSupported()).toBe(true);
    spy.mockRestore();
  });

  it('um erro ao criar o contexto é "não há", não uma falha da tela', () => {
    const spy = vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(() => {
      throw new Error('bloqueado');
    });

    expect(canvasSupported()).toBe(false);
    spy.mockRestore();
  });
});

describe('o que a cor e o traço dizem', () => {
  const graph = brain();
  const everything = new Set(graph.nodes.map((node) => node.id));

  it('a cor é o estado do nó, na ordem: selecionado, violação, desatualizado, externo', () => {
    const plain = graph.nodes.find((node) => !node.outdated && node.category === 'file' && !node.evidence?.violations);
    const outdated = graph.nodes.find((node) => node.outdated);
    expect(plain && nodeTone(plain, false)).toBe('neutral');
    expect(plain && nodeTone(plain, true)).toBe('selected');
    expect(outdated && nodeTone(outdated, false)).toBe('warning');
    expect(nodeTone({ ...(plain as BrainNode), category: 'external' }, false)).toBe('info');
    expect(
      nodeTone(
        { ...(plain as BrainNode), evidence: { commits: 0, violations: 2, anchored: 0, pullRequests: 0 } },
        false
      )
    ).toBe('danger');
  });

  it('violação e desatualizado ganham uma marca própria além da cor, e continuam marcados com o item escolhido', () => {
    const plain = graph.nodes.find((node) => !node.outdated && node.category === 'file' && !node.evidence?.violations)!;
    const violated = { ...plain, evidence: { commits: 0, violations: 2, anchored: 0, pullRequests: 0 } };
    const outdated = { ...plain, outdated: true };

    expect(nodeMark(plain)).toBeNull();
    expect(nodeMark({ ...plain, category: 'external' })).toBeNull();
    expect(nodeMark(violated)).toBe('alert');
    expect(nodeMark(outdated)).toBe('clock');
    // A violação vence o desatualizado, como na cor; as duas marcas são diferentes entre si.
    expect(nodeMark({ ...violated, outdated: true })).toBe('alert');
    // Escolher o item troca a cor para a da seleção, mas não apaga o que o Spock sabe dele.
    expect(nodeTone(violated, true)).toBe('selected');
    expect(nodeMark(violated)).toBe('alert');
  });

  it('o traço diz como o Spock sabe da ligação', () => {
    const edge = { id: 'e', source: 'a', target: 'b', count: 1 } as const;
    expect(lineStyle({ ...edge, kind: 'contains', proof: 'structure' })).toBe('structure');
    expect(lineStyle({ ...edge, kind: 'imports', proof: 'detected' })).toBe('detected');
    expect(lineStyle({ ...edge, kind: 'anchors', proof: 'declared' })).toBe('declared');
    expect(lineStyle({ ...edge, kind: 'anchors', proof: 'broken' })).toBe('broken');
  });

  it('a legenda soma o que passa pelos filtros e nada além', () => {
    const all = legendCounts(graph, everything, null);
    expect(all.nodes).toBe(graph.nodes.length);
    expect(all.edges).toBe(graph.edges.length);
    expect(Object.values(all.tones).reduce((a, b) => a + b, 0)).toBe(all.nodes);
    expect(Object.values(all.lines).reduce((a, b) => a + b, 0)).toBe(all.edges);

    const one = legendCounts(graph, new Set([graph.nodes[0]!.id]), null);
    expect(one.nodes).toBe(1);
    expect(one.edges).toBe(0);
  });
});

describe('profundidade da cena', () => {
  const index = indexGraph(brain());
  const FECHAMENTO = nodeIds.file('src/Loja/Pedidos/Fechamento.cs');

  it('sem seleção não há profundidade: a cena é um disco', () => {
    expect(sceneDepths(index, null)).toBeNull();
    expect(sceneDepths(index, 'file:nao-existe')).toBeNull();
  });

  it('conta saltos de relação até o selecionado, e o que não chega vai ao último nível', () => {
    const depths = sceneDepths(index, FECHAMENTO)!;
    expect(depths.get(FECHAMENTO)).toBe(0);
    expect(depths.get(nodeIds.file('src/Loja/Frete/Tabela.cs'))).toBe(1);
    expect(depths.size).toBe(index.byId.size);
    expect(Math.max(...depths.values())).toBeLessThanOrEqual(7);
  });

  it('o teto da cena vale para nós e para arestas', () => {
    expect(overCeiling(SCENE_LIMITS.nodes, SCENE_LIMITS.edges)).toBe(false);
    expect(overCeiling(SCENE_LIMITS.nodes + 1, 0)).toBe(true);
    expect(overCeiling(0, SCENE_LIMITS.edges + 1)).toBe(true);
  });
});
