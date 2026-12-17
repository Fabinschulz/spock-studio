import { act, cleanup, render, renderHook, screen } from '@testing-library/react';
import { useRef } from 'react';
import { afterEach, describe, expect, it } from 'vitest';

import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';

import { arriveIn, changeIn, gsap } from './motion';
import { useArrivals, useChangeMotion, useMotionAllowed, useResultReveal } from './motion-hooks';

resetMotionAfterEach();
afterEach(cleanup);

function opacityOf(testId: string): string {
  return screen.getByTestId(testId).style.opacity;
}

function Changing({ value }: { value: string }) {
  const ref = useRef<HTMLDivElement>(null);
  useChangeMotion(ref, value, () => {
    changeIn(ref.current?.querySelector('[data-testid="target"]') ?? null);
  });
  return (
    <div ref={ref}>
      <span data-testid="target">{value}</span>
    </div>
  );
}

function List({ ids }: { ids: string[] }) {
  const ref = useRef<HTMLUListElement>(null);
  useArrivals(ref, '[data-item]', ids, (arrived) => {
    arriveIn(arrived);
  });
  return (
    <ul ref={ref}>
      {ids.map((id) => (
        <li key={id} data-item data-motion-key={id} data-testid={`item-${id}`}>
          {id}
        </li>
      ))}
    </ul>
  );
}

function Result({ ready }: { ready: boolean }) {
  const ref = useRef<HTMLDivElement>(null);
  useResultReveal(ref, ready, { cards: '[data-card]', conclusions: '[data-verdict]' });
  return (
    <div ref={ref}>
      <div data-card data-testid="card-1" />
      <div data-card data-testid="card-2" />
      <span data-verdict data-testid="verdict" />
    </div>
  );
}

describe('useMotionAllowed', () => {
  it('sem matchMedia, não', () => {
    const { result } = renderHook(() => useMotionAllowed());
    expect(result.current).toBe(false);
  });

  it('acompanha a preferência da pessoa durante o uso', () => {
    const preference = mockMotionPreference(true);
    const { result } = renderHook(() => useMotionAllowed());
    expect(result.current).toBe(true);

    act(() => preference.set(false));
    expect(result.current).toBe(false);

    act(() => preference.set(true));
    expect(result.current).toBe(true);
  });
});

describe('useChangeMotion', () => {
  it('não anima na montagem: o que já estava lá fica no lugar', () => {
    mockMotionPreference(true);
    render(<Changing value="a" />);
    expect(opacityOf('target')).toBe('');
  });

  it('anima quando a chave muda', () => {
    mockMotionPreference(true);
    const { rerender } = render(<Changing value="a" />);
    rerender(<Changing value="b" />);

    expect(Number(opacityOf('target'))).toBeGreaterThan(0);
    expect(Number(opacityOf('target'))).toBeLessThan(1);
  });

  it('com a mesma chave não repete', () => {
    mockMotionPreference(true);
    const { rerender } = render(<Changing value="a" />);
    rerender(<Changing value="b" />);
    act(() => {
      gsap.globalTimeline.clear();
    });
    screen.getByTestId('target').style.opacity = '';
    rerender(<Changing value="b" />);

    expect(opacityOf('target')).toBe('');
  });

  it('com movimento reduzido nada anima e o conteúdo fica final de imediato', () => {
    mockMotionPreference(false);
    const { rerender } = render(<Changing value="a" />);
    rerender(<Changing value="b" />);

    expect(opacityOf('target')).toBe('');
    expect(screen.getByTestId('target')).toHaveTextContent('b');
    expect(gsap.getTweensOf(screen.getByTestId('target'))).toHaveLength(0);
  });

  it('desfaz tudo ao sair do ar', () => {
    mockMotionPreference(true);
    const { rerender, unmount } = render(<Changing value="a" />);
    rerender(<Changing value="b" />);
    const target = screen.getByTestId('target');
    expect(gsap.getTweensOf(target).length).toBeGreaterThan(0);

    unmount();
    expect(gsap.getTweensOf(target)).toHaveLength(0);
  });

  it('a preferência por movimento reduzido no meio do uso desfaz o que estava em curso', () => {
    const preference = mockMotionPreference(true);
    const { rerender } = render(<Changing value="a" />);
    rerender(<Changing value="b" />);
    expect(gsap.getTweensOf(screen.getByTestId('target')).length).toBeGreaterThan(0);

    act(() => preference.set(false));
    expect(gsap.getTweensOf(screen.getByTestId('target'))).toHaveLength(0);
    expect(opacityOf('target')).toBe('');
  });
});

describe('useArrivals', () => {
  it('só anima o que chegou depois da montagem', () => {
    mockMotionPreference(true);
    const { rerender } = render(<List ids={['a', 'b']} />);
    expect(opacityOf('item-a')).toBe('');
    expect(opacityOf('item-b')).toBe('');

    rerender(<List ids={['a', 'b', 'c']} />);
    expect(opacityOf('item-a')).toBe('');
    expect(opacityOf('item-b')).toBe('');
    expect(opacityOf('item-c')).toBe('0');
  });

  it('um item trocado por outro anima só o novo', () => {
    mockMotionPreference(true);
    const { rerender } = render(<List ids={['a', 'b']} />);
    rerender(<List ids={['a', 'c']} />);

    expect(opacityOf('item-a')).toBe('');
    expect(opacityOf('item-c')).toBe('0');
  });

  it('quem sai e depois volta conta como novo, mas quem fica não se mexe', () => {
    mockMotionPreference(true);
    const { rerender } = render(<List ids={['a', 'b']} />);
    rerender(<List ids={['a']} />);
    rerender(<List ids={['a', 'b']} />);

    expect(opacityOf('item-a')).toBe('');
    expect(opacityOf('item-b')).toBe('0');
  });

  it('com movimento reduzido nada anima', () => {
    mockMotionPreference(false);
    const { rerender } = render(<List ids={['a']} />);
    rerender(<List ids={['a', 'b']} />);

    expect(opacityOf('item-b')).toBe('');
  });

  it('desfaz tudo ao sair do ar', () => {
    mockMotionPreference(true);
    const { rerender, unmount } = render(<List ids={['a']} />);
    rerender(<List ids={['a', 'b']} />);
    const item = screen.getByTestId('item-b');

    unmount();
    expect(gsap.getTweensOf(item)).toHaveLength(0);
  });
});

describe('useResultReveal (gancho do painel de resultado e dos Juízes)', () => {
  it('nunca anima antes de o dado existir', () => {
    mockMotionPreference(true);
    render(<Result ready={false} />);

    expect(opacityOf('card-1')).toBe('');
    expect(gsap.getTweensOf(screen.getByTestId('card-1'))).toHaveLength(0);
  });

  it('o resultado que acabou de chegar entra em sequência e o veredito assenta depois', () => {
    mockMotionPreference(true);
    const { rerender } = render(<Result ready={false} />);
    rerender(<Result ready />);

    expect(opacityOf('card-1')).toBe('0');
    expect(opacityOf('card-2')).toBe('0');
    expect(opacityOf('verdict')).toBe('0');
    const verdict = gsap.getTweensOf(screen.getByTestId('verdict'))[0]!;
    const card = gsap.getTweensOf(screen.getByTestId('card-1'))[0]!;
    // O veredito só começa depois de os cartões estarem a caminho: nunca antes deles.
    expect(verdict.delay()).toBeGreaterThan(card.delay());
  });

  it('um painel que já nasce pronto (reaberto) não anima: não é novidade', () => {
    mockMotionPreference(true);
    render(<Result ready />);

    expect(opacityOf('card-1')).toBe('');
    expect(opacityOf('verdict')).toBe('');
  });

  it('com movimento reduzido o resultado aparece final de imediato', () => {
    mockMotionPreference(false);
    const { rerender } = render(<Result ready={false} />);
    rerender(<Result ready />);

    expect(opacityOf('card-1')).toBe('');
    expect(opacityOf('verdict')).toBe('');
  });

  it('desfaz tudo ao sair do ar', () => {
    mockMotionPreference(true);
    const { rerender, unmount } = render(<Result ready={false} />);
    rerender(<Result ready />);
    const card = screen.getByTestId('card-1');

    unmount();
    expect(gsap.getTweensOf(card)).toHaveLength(0);
  });
});
