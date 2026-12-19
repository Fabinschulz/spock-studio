import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ActorMark } from './ActorMark';

describe('ActorMark', () => {
  it('diz quem fez em texto, com o glifo escondido do leitor de tela', () => {
    render(<ActorMark actor="spock" />);

    const mark = screen.getByText('Spock');
    expect(mark).toHaveAttribute('data-actor', 'spock');
    expect(mark.querySelector('[aria-hidden="true"]')).toHaveTextContent('◆');
  });

  it('o agente externo é o contorno, e o nome pode ser o da ferramenta', () => {
    render(<ActorMark actor="agent" label="Claude Code" />);

    const mark = screen.getByText('Claude Code');
    expect(mark.querySelector('[aria-hidden="true"]')).toHaveTextContent('◇');
  });

  it('cada ator tem nome e glifo próprios', () => {
    render(
      <>
        <ActorMark actor="check" />
        <ActorMark actor="proven" />
        <ActorMark actor="person" />
      </>
    );

    expect(screen.getByText('Verificação')).toBeInTheDocument();
    expect(screen.getByText('Comprovado')).toBeInTheDocument();
    expect(screen.getByText('Você')).toBeInTheDocument();
  });
});
