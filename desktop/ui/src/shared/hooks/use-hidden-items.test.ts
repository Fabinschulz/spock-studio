import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useHiddenItems } from './use-hidden-items';

const KEY = 'spock.test.hidden';

describe('useHiddenItems', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('começa sem nada escondido e guarda o que a pessoa tira da lista', () => {
    const { result } = renderHook(() => useHiddenItems(KEY));
    expect(result.current.hidden.size).toBe(0);

    act(() => {
      expect(result.current.hide('a')).toBe(true);
    });

    expect([...result.current.hidden]).toEqual(['a']);
    expect(JSON.parse(window.localStorage.getItem(KEY) ?? '[]')).toEqual(['a']);
  });

  it('restaurar devolve só o item pedido, e restaurar tudo respeita o filtro', () => {
    const { result } = renderHook(() => useHiddenItems(KEY));
    act(() => {
      result.current.hide('p1:a');
      result.current.hide('p1:b');
      result.current.hide('p2:c');
    });

    act(() => void result.current.restore('p1:a'));
    expect([...result.current.hidden].sort()).toEqual(['p1:b', 'p2:c']);

    act(() => void result.current.restoreAll((id) => id.startsWith('p1:')));
    expect([...result.current.hidden]).toEqual(['p2:c']);

    act(() => void result.current.restoreAll());
    expect(result.current.hidden.size).toBe(0);
  });

  it('a escolha vale na próxima abertura e entre usos da mesma lista', () => {
    const first = renderHook(() => useHiddenItems(KEY));
    act(() => void first.result.current.hide('a'));
    first.unmount();

    const second = renderHook(() => useHiddenItems(KEY));
    expect(second.result.current.hidden.has('a')).toBe(true);
  });

  it('listas diferentes não se misturam', () => {
    const one = renderHook(() => useHiddenItems('spock.test.one'));
    const two = renderHook(() => useHiddenItems('spock.test.two'));

    act(() => void one.result.current.hide('a'));

    expect(one.result.current.hidden.has('a')).toBe(true);
    expect(two.result.current.hidden.has('a')).toBe(false);
  });

  it('se o armazenamento recusa a gravação, a tela segue a escolha e o hook avisa que não ficou guardada', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('cheio');
    });
    const { result } = renderHook(() => useHiddenItems('spock.test.recusa'));

    let saved = true;
    act(() => {
      saved = result.current.hide('a');
    });

    expect(saved).toBe(false);
    expect(result.current.hidden.has('a')).toBe(true);
  });

  it('um valor guardado que não é uma lista de textos é ignorado', () => {
    window.localStorage.setItem(KEY, '{"a":1}');
    const { result } = renderHook(() => useHiddenItems(KEY));
    expect(result.current.hidden.size).toBe(0);
  });
});
