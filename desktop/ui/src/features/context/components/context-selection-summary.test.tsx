import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ContextSelectionSummary } from './context-selection-summary';

describe('ContextSelectionSummary', () => {
  it('não renderiza nada sem peças', () => {
    const { container } = render(<ContextSelectionSummary selection={[]} />);
    expect(container).toBeEmptyDOMElement();
  });

  it('mostra peça usada e pulada com motivo', () => {
    render(
      <ContextSelectionSummary
        selection={[
          { piece: 'identity', state: 'used', reason: null, itemCount: 2, omittedCount: 0 },
          {
            piece: 'lexical',
            state: 'skipped',
            reason: 'sem focus: evidência lexical não pedida',
            itemCount: 0,
            omittedCount: 0
          }
        ]}
      />
    );

    expect(screen.getByLabelText('Como o Spock amplificou o contexto')).toBeInTheDocument();
    expect(screen.getByText(/Identidade: usou/)).toBeInTheDocument();
    expect(screen.getByText('2 item(ns)')).toBeInTheDocument();
    expect(screen.getByText(/Léxico: pulou/)).toBeInTheDocument();
    expect(screen.getByText(/sem focus: evidência lexical não pedida/)).toBeInTheDocument();
  });
});
