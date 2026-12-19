import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ContextSelectionSummary } from '../../components/context-selection-summary';

describe('ContextSelectionSummary', () => {
  it('não renderiza nada sem peças nem omitidos', () => {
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

  it('com omitted[].code, resume os motivos estáveis e mantém os chips used/skipped', () => {
    render(
      <ContextSelectionSummary
        selection={[
          { piece: 'identity', state: 'used', reason: null, itemCount: 1, omittedCount: 0 },
          {
            piece: 'structural',
            state: 'used',
            reason: null,
            itemCount: 2,
            omittedCount: 2
          },
          {
            piece: 'connectors',
            state: 'skipped',
            reason: 'ide_closed: A política do vínculo fecha esta fonte para a IDE.',
            itemCount: 0,
            omittedCount: 1
          }
        ]}
        omitted={[
          { section: 'history', ref: 'run-9', code: 'budget', reason: 'Não coube no orçamento de tokens.' },
          {
            section: 'policies',
            ref: 'jira-1',
            code: 'ide_closed',
            reason: 'A política do vínculo fecha esta fonte para a IDE.'
          },
          { section: 'releases', ref: 'rel-1', code: 'budget', reason: 'Não coube no orçamento de tokens.' }
        ]}
      />
    );

    expect(screen.getByText(/Identidade: usou/)).toBeInTheDocument();
    expect(screen.getByText(/Estrutural: usou/)).toBeInTheDocument();
    expect(screen.getByText('2 item(ns)')).toBeInTheDocument();
    expect(screen.queryByText(/de fora$/)).not.toBeInTheDocument();
    expect(screen.getByText(/Conectores: pulou/)).toBeInTheDocument();
    expect(screen.getByText('fonte fechada à IDE')).toBeInTheDocument();
    expect(screen.getByText(/3 itens ficaram de fora: orçamento \(2\), fonte fechada à IDE/)).toBeInTheDocument();
  });

  it('sem omitted[].code, Boots antigos ainda mostram a contagem na peça usada', () => {
    render(
      <ContextSelectionSummary
        selection={[{ piece: 'structural', state: 'used', reason: null, itemCount: 1, omittedCount: 1 }]}
      />
    );

    expect(screen.getByText('1 item(ns), 1 de fora')).toBeInTheDocument();
  });
});
