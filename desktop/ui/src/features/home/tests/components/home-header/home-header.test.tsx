import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';
import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';
import { gsap } from '@/shared/motion';

import { ConversationWelcome, HomeHeader } from '../../../components/home-header/home-header';

resetMotionAfterEach();

describe('HomeHeader · barra compacta', () => {
  it('leva o seletor de projeto, o título da conversa e as ações', () => {
    render(
      <MemoryRouter>
        <HomeHeader
          project={<button type="button">loja-api</button>}
          conversationTitle="Riscos da migração"
          actions={<button type="button">Conversas</button>}
        />
      </MemoryRouter>
    );

    expect(screen.getByRole('button', { name: 'loja-api' })).toBeInTheDocument();
    expect(screen.getByText('Riscos da migração')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Conversas' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { level: 1 })).not.toBeInTheDocument();
  });
});

describe('ConversationWelcome · conversa vazia', () => {
  it('convida ao pedido com o contexto do projeto', () => {
    render(<ConversationWelcome projectName="loja-api" />);

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('O que vamos construir hoje?');
    expect(screen.getByText(/O Spock usa o contexto de loja-api/)).toBeInTheDocument();
  });

  it('sem projeto, convida a abrir um', () => {
    render(<ConversationWelcome projectName={null} />);

    expect(screen.getByText(/Abra um projeto para pedir com contexto/)).toBeInTheDocument();
  });
});

describe('ConversationWelcome · fundo de rede neural', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('com movimento liberado, a rede é só ambiente: some para leitores de tela e fica atrás do texto', async () => {
    mockMotionPreference(true);
    const { container } = render(<ConversationWelcome projectName="loja-api" />);

    const canvas = container.querySelector('canvas');
    expect(canvas).toHaveAttribute('aria-hidden', 'true');
    expect(screen.getByRole('heading', { level: 1 })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('com movimento reduzido a rede nem existe e o convite aparece inteiro', () => {
    mockMotionPreference(false);
    const { container } = render(<ConversationWelcome projectName="loja-api" />);

    expect(container.querySelector('canvas')).toBeNull();
    expect(screen.getByText(/O Spock usa o contexto de loja-api/)).toBeInTheDocument();
  });

  it('some assim que a conversa começa: sem relógio nem canvas depois de desmontar', () => {
    mockMotionPreference(true);
    const draws = vi.fn();
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
      clearRect: draws,
      beginPath: vi.fn(),
      moveTo: vi.fn(),
      lineTo: vi.fn(),
      stroke: vi.fn(),
      arc: vi.fn(),
      fill: vi.fn(),
      setTransform: vi.fn()
    } as unknown as CanvasRenderingContext2D);
    const { container, unmount } = render(<ConversationWelcome projectName="loja-api" />);
    gsap.ticker.tick();
    const running = draws.mock.calls.length;
    expect(running).toBeGreaterThan(0);

    unmount();
    gsap.ticker.tick();
    gsap.ticker.tick();
    expect(draws.mock.calls.length).toBe(running);
    expect(container.querySelector('canvas')).toBeNull();
  });
});
