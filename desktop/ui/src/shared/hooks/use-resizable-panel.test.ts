import { act, renderHook } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { clampPanelSize, useResizablePanel } from './use-resizable-panel';

const options = { key: 'teste', min: 200, initial: 280 };

beforeEach(() => window.localStorage.clear());

describe('clampPanelSize', () => {
  it('respeita o mínimo e a fração da janela', () => {
    expect(clampPanelSize(50, 200, 1000, 0.5)).toBe(200);
    expect(clampPanelSize(900, 200, 1000, 0.5)).toBe(500);
    expect(clampPanelSize(320.4, 200, 1000, 0.5)).toBe(320);
  });

  it('numa janela estreita o mínimo vence a fração', () => {
    expect(clampPanelSize(300, 200, 300, 0.5)).toBe(200);
  });
});

describe('useResizablePanel', () => {
  it('começa no tamanho inicial e expandido', () => {
    const { result } = renderHook(() => useResizablePanel(options));
    expect(result.current.size).toBe(280);
    expect(result.current.collapsed).toBe(false);
  });

  it('limita o que o arrasto pede e lembra para a próxima abertura', () => {
    const first = renderHook(() => useResizablePanel(options));
    act(() => first.result.current.resize(10));
    expect(first.result.current.size).toBe(200);
    act(() => first.result.current.resize(320));
    first.unmount();

    const second = renderHook(() => useResizablePanel(options));
    expect(second.result.current.size).toBe(320);
  });

  it('recolher também vale para a próxima abertura', () => {
    const first = renderHook(() => useResizablePanel(options));
    act(() => first.result.current.toggle());
    first.unmount();

    expect(renderHook(() => useResizablePanel(options)).result.current.collapsed).toBe(true);
  });

  it('um valor guardado que não é número volta ao inicial', () => {
    window.localStorage.setItem('spock.panel.teste.size', 'abc');
    expect(renderHook(() => useResizablePanel(options)).result.current.size).toBe(280);
  });
});
