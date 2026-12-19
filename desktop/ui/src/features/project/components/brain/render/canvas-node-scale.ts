import { VIEW } from './canvas-view';

export interface NodeScales {
  /** Dá o próximo passo da escala do nó; `moving` diz que ainda não chegou à meta e o quadro seguinte é preciso. */
  step(id: string, chosen: boolean, hovered: boolean): { value: number; moving: boolean };
  /** A escala atual, sem avançar; 1 para quem não está animado. */
  current(id: string): number;
  clear(): void;
}

/** A escala do nó sobe ao passar o cursor e ao escolher, sem salto; com movimento reduzido vai direto. */
export function createNodeScales(reducedMotion: boolean): NodeScales {
  const scales = new Map<string, number>();
  return {
    step(id, chosen, hovered) {
      const goal = chosen ? VIEW.selectScale : hovered ? VIEW.hoverScale : 1;
      const current = scales.get(id) ?? 1;
      const next = reducedMotion || Math.abs(goal - current) < 0.004 ? goal : current + (goal - current) * 0.28;
      if (next === 1) scales.delete(id);
      else scales.set(id, next);
      return { value: next, moving: next !== goal };
    },
    current: (id) => scales.get(id) ?? 1,
    clear: () => scales.clear()
  };
}
