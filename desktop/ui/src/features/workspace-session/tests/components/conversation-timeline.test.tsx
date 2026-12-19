import type { WorkspaceSessionMessage } from '@/shared/schema';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ConversationTimeline } from '../../components/conversation-timeline';

const message = (patch: Partial<WorkspaceSessionMessage>): WorkspaceSessionMessage => ({
  id: 'msg-000000000001',
  role: 'assistant',
  text: 'Em src/Frete/Tabela.cs, linha 3.',
  bootId: null,
  at: '2026-12-15T12:00:00Z',
  attachments: [],
  tools: [],
  ...patch
});

describe('ConversationTimeline · de onde veio a resposta', () => {
  const tools = [
    {
      capabilityId: 'engineering.knowledge_search',
      name: 'Busca no projeto',
      status: 'completed' as const,
      headline: '2 trechos do projeto casam com a busca.',
      errorCode: null,
      query: 'cálculo de frete'
    }
  ];

  it('a resposta guardada com leituras pede a explicação a quem desenha', () => {
    render(
      <ConversationTimeline
        messages={[message({ tools })]}
        renderReads={(item) => <p data-testid="reads">{item.tools.length} leitura</p>}
      />
    );

    expect(screen.getByText('Em src/Frete/Tabela.cs, linha 3.')).toBeInTheDocument();
    expect(screen.getByTestId('reads')).toHaveTextContent('1 leitura');
  });

  it('sem leituras, ou numa mensagem do Boot, nada é pedido', () => {
    render(
      <ConversationTimeline
        messages={[message({}), message({ id: 'msg-000000000002', bootId: 'boot-1', tools })]}
        renderReads={() => <p data-testid="reads">x</p>}
      />
    );

    expect(screen.queryByTestId('reads')).not.toBeInTheDocument();
  });
});

describe('ConversationTimeline · abrindo a conversa', () => {
  it('enquanto abre, mostra o formato da conversa e diz em texto o que está carregando', () => {
    const { container } = render(<ConversationTimeline messages={[]} loading />);

    expect(screen.getByRole('status')).toHaveTextContent('Abrindo a conversa…');
    expect(container.querySelectorAll('[aria-hidden="true"]').length).toBeGreaterThanOrEqual(3);
  });

  it('com a conversa vazia e sem carregar, não ocupa lugar', () => {
    const { container } = render(<ConversationTimeline messages={[]} />);

    expect(container).toBeEmptyDOMElement();
  });
});
