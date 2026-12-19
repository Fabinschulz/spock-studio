import type { ConversationToolUse } from '@/shared/schema';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';
import { mockMotionPreference, resetMotionAfterEach } from '@/test/motion';
import { gsap } from '@/shared/motion';

import { ConversationTurnProgress } from '../../components/conversation-turn-view';

resetMotionAfterEach();
afterEach(cleanup);

const read = (name: string): ConversationToolUse => ({
  capabilityId: `engineering.${name}`,
  name,
  status: 'completed',
  headline: 'ok',
  errorCode: null,
  query: null
});

describe('ConversationTurnProgress · movimento', () => {
  it('a etapa mostra o que o motor está fazendo e não anima na primeira vez', () => {
    mockMotionPreference(true);
    render(<ConversationTurnProgress stage="thinking" tools={[]} />);

    expect(screen.getByText('Pensando no pedido…').style.opacity).toBe('');
  });

  it('a etapa que mudou reacende uma vez, sem sumir, e o texto novo já está lá', () => {
    mockMotionPreference(true);
    const { rerender } = render(<ConversationTurnProgress stage="thinking" tools={[]} />);
    rerender(<ConversationTurnProgress stage="tool" tools={[]} />);

    const stage = screen.getByText('Lendo os dados do projeto…');
    expect(Number(stage.style.opacity)).toBeGreaterThan(0);
    expect(Number(stage.style.opacity)).toBeLessThan(1);
    for (const tween of gsap.getTweensOf(stage)) expect(tween.repeat()).toBe(0);
  });

  it('cada leitura que o motor concluiu entra uma vez; as anteriores ficam no lugar', () => {
    mockMotionPreference(true);
    const { rerender } = render(<ConversationTurnProgress stage="tool" tools={[read('a')]} />);
    expect(screen.getByText('a').closest('li')!.style.opacity).toBe('');

    rerender(<ConversationTurnProgress stage="tool" tools={[read('a'), read('b')]} />);
    expect(screen.getByText('a').closest('li')!.style.opacity).toBe('');
    expect(screen.getByText('b').closest('li')!.style.opacity).toBe('0');
  });

  it('com movimento reduzido nada anima e tudo já está final', () => {
    mockMotionPreference(false);
    const { container, rerender } = render(<ConversationTurnProgress stage="thinking" tools={[]} />);
    rerender(<ConversationTurnProgress stage="answering" tools={[read('a')]} preview="Resposta" />);

    expect(screen.getByText('Escrevendo a resposta…')).toBeInTheDocument();
    expect(container.querySelectorAll('[style*="opacity"]')).toHaveLength(0);
  });

  it('ao sair do ar não deixa tween para trás', () => {
    mockMotionPreference(true);
    const { rerender, unmount } = render(<ConversationTurnProgress stage="thinking" tools={[]} />);
    rerender(<ConversationTurnProgress stage="tool" tools={[read('a')]} />);
    const stage = screen.getByText('Lendo os dados do projeto…');
    expect(gsap.getTweensOf(stage).length).toBeGreaterThan(0);

    unmount();
    expect(gsap.getTweensOf(stage)).toHaveLength(0);
  });

  it('segue acessível: a região anunciada continua sendo só a etapa e as leituras', async () => {
    mockMotionPreference(true);
    const { container, rerender } = render(<ConversationTurnProgress stage="thinking" tools={[]} />);
    rerender(<ConversationTurnProgress stage="tool" tools={[read('a')]} preview="rascunho" />);

    expect(screen.getByRole('status')).not.toHaveTextContent('rascunho');
    await expectNoA11yViolations(container);
  });
});
