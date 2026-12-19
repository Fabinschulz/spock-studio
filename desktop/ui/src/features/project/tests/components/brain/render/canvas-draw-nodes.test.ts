import { describe, expect, it } from 'vitest';

import { createCamera, project } from '../../../../components/brain/render/brain-camera';
import { FALLBACK } from '../../../../components/brain/render/brain-palette';
import { depthOrder, type DrawFrame } from '../../../../components/brain/render/canvas-frame';
import { drawMark, drawNodes } from '../../../../components/brain/render/canvas-draw-nodes';
import { createNodeScales } from '../../../../components/brain/render/canvas-node-scale';
import { buildCanvasScene, pointOf } from '../../../../components/brain/render/canvas-scene';
import { VIEW } from '../../../../components/brain/render/canvas-view';
import type { BrainGraph, BrainNode } from '../../../../domain/brain/brain-model';
import { brain } from '../../../support/brain-test-data';

/** Um contexto que só anota o que lhe pedem: o desenho vira uma lista de chamadas, que o teste lê. */
function recorder() {
  const calls: string[] = [];
  const state: Record<string, unknown> = {};
  const ctx = new Proxy(
    {},
    {
      get(_target, name: string) {
        if (name === 'createRadialGradient') return () => ({ addColorStop: () => undefined });
        if (name in state) return state[name];
        return (...args: unknown[]) => {
          calls.push(`${name}(${args.length})`);
        };
      },
      set(_target, name: string, value: unknown) {
        state[name] = value;
        if (name === 'fillStyle' || name === 'strokeStyle') calls.push(`${name}=${String(value)}`);
        return true;
      }
    }
  ) as unknown as CanvasRenderingContext2D;
  return { ctx, calls };
}

const TONE: [number, number, number] = [242, 118, 110];
const INK: [number, number, number] = [16, 16, 16];

describe('a marca de estado no desenho', () => {
  it('violação é um disco cheio com exclamação, e desatualizado é um aro com ponteiros: não se confundem', () => {
    const alert = recorder();
    const clock = recorder();

    drawMark(alert.ctx, 'alert', 10, 10, TONE, INK, 1);
    drawMark(clock.ctx, 'clock', 10, 10, TONE, INK, 1);

    expect(alert.calls[0]).toBe('save(0)');
    expect(alert.calls.at(-1)).toBe('restore(0)');
    // O disco do alerta é preenchido com o tom; o do relógio, com a cor de fundo (só o aro leva o tom).
    expect(alert.calls.find((call) => call.startsWith('fillStyle='))).toBe('fillStyle=rgba(242,118,110,1)');
    expect(clock.calls.find((call) => call.startsWith('fillStyle='))).toBe('fillStyle=rgba(16,16,16,1)');
    expect(alert.calls).not.toEqual(clock.calls);
  });

  it('a marca acompanha a opacidade do nó', () => {
    const dim = recorder();

    drawMark(dim.ctx, 'alert', 0, 0, TONE, INK, 0.3);

    expect(dim.calls).toContain('fillStyle=rgba(242,118,110,0.3)');
  });
});

describe('os nós no desenho', () => {
  const graph = brain();
  const plain = graph.nodes.find((node) => !node.outdated && !node.evidence?.violations && node.category === 'file')!;
  const outdated = graph.nodes.find((node) => node.outdated)!;

  const frameOf = (nodes: BrainNode[], selectedId: string | null = null) => {
    const trimmed: BrainGraph = { ...graph, nodes, edges: [] };
    const positions = new Map(nodes.map((node, index) => [node.id, [index * 10, 0, 0] as [number, number, number]]));
    const scene = buildCanvasScene({
      graph: trimmed,
      positions,
      visible: new Set(nodes.map((node) => node.id)),
      selectedId,
      depths: null
    });
    const camera = createCamera();
    const projected = scene.base.map((_, index) => project(camera, pointOf(scene, index, 1), 800, 600));
    const { ctx, calls } = recorder();
    const frame: DrawFrame = {
      ctx,
      scene,
      colors: FALLBACK,
      stage: { width: 800, height: 600 },
      projected,
      k: 1,
      selectedId,
      hoveredId: null,
      floor: VIEW.graphicFloor
    };
    drawNodes(frame, depthOrder(scene, projected), createNodeScales(true));
    return calls;
  };

  it('um nó sem alerta não leva marca; um desatualizado leva, e o mesmo vale com o item escolhido', () => {
    const quiet = frameOf([plain]);
    const marked = frameOf([outdated]);
    const chosen = frameOf([outdated], outdated.id);

    // A marca tem estado próprio (`save`/`restore`) que o nó em si não usa.
    expect(quiet.filter((call) => call === 'save(0)')).toHaveLength(0);
    expect(marked.filter((call) => call === 'save(0)')).toHaveLength(1);
    expect(chosen.filter((call) => call === 'save(0)')).toHaveLength(1);
  });
});
