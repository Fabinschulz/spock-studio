import { describe, expect, it } from 'vitest';

import { createNodeScales } from '../../../../components/brain/render/canvas-node-scale';
import { VIEW } from '../../../../components/brain/render/canvas-view';

describe('escala do nó', () => {
  it('quem não está em foco fica em 1 e não guarda estado', () => {
    const scales = createNodeScales(false);

    expect(scales.step('a', false, false)).toEqual({ value: 1, moving: false });
    expect(scales.current('a')).toBe(1);
  });

  it('sobe aos poucos ao passar o cursor e avisa que ainda se move', () => {
    const scales = createNodeScales(false);

    const first = scales.step('a', false, true);
    const second = scales.step('a', false, true);

    expect(first.value).toBeGreaterThan(1);
    expect(first.value).toBeLessThan(VIEW.hoverScale);
    expect(first.moving).toBe(true);
    expect(second.value).toBeGreaterThan(first.value);
    expect(scales.current('a')).toBe(second.value);
  });

  it('chega à meta e para de se mover; escolher pesa mais que passar o cursor', () => {
    const scales = createNodeScales(false);
    let step = scales.step('a', true, true);
    for (let i = 0; i < 60 && step.moving; i += 1) step = scales.step('a', true, true);

    expect(step).toEqual({ value: VIEW.selectScale, moving: false });
  });

  it('ao largar, volta a 1 e esquece o nó', () => {
    const scales = createNodeScales(false);
    scales.step('a', false, true);
    let step = scales.step('a', false, false);
    for (let i = 0; i < 80 && step.moving; i += 1) step = scales.step('a', false, false);

    expect(step).toEqual({ value: 1, moving: false });
    expect(scales.current('a')).toBe(1);
  });

  it('com movimento reduzido vai direto à meta', () => {
    const scales = createNodeScales(true);

    expect(scales.step('a', false, true)).toEqual({ value: VIEW.hoverScale, moving: false });
  });

  it('limpar esquece todos', () => {
    const scales = createNodeScales(true);
    scales.step('a', true, false);
    scales.clear();

    expect(scales.current('a')).toBe(1);
  });
});
