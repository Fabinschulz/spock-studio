import { describe, expect, it, vi } from 'vitest';

import { createValueStore } from './value-store';

describe('createValueStore', () => {
  it('guarda o valor e avisa quem acompanha quando ele muda', () => {
    const store = createValueStore(1);
    const listener = vi.fn();
    store.subscribe(listener);

    store.set(2);

    expect(store.get()).toBe(2);
    expect(listener).toHaveBeenCalledTimes(1);
  });

  it('não avisa quando o valor é o mesmo', () => {
    const store = createValueStore('a');
    const listener = vi.fn();
    store.subscribe(listener);

    store.set('a');

    expect(listener).not.toHaveBeenCalled();
  });

  it('quem deixou de acompanhar não é mais avisado', () => {
    const store = createValueStore(0);
    const listener = vi.fn();
    const stop = store.subscribe(listener);
    stop();

    store.set(1);

    expect(listener).not.toHaveBeenCalled();
  });
});
