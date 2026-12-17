import { MOTION, motionAllowed, staggerIn, useMotion } from '@/shared/motion';
import { useEffect, useRef } from 'react';

interface ConversationViewportOptions {
  /** Há conversa na tela; sem ela, a tela começa do topo (boas-vindas e recentes). */
  started: boolean;
  sessionId: string;
  /** Quantas falas a conversa mostra agora, contando o pedido pendente e a vez do Spock. */
  turnCount: number;
  /** O tamanho do texto que chega enquanto o modelo escreve: a rolagem acompanha sem animar. */
  previewLength: number;
}

/** Quem rolou para ler o começo não é puxado de volta; quem está no fim acompanha a resposta enquanto ela chega. */
export function useConversationViewport({ started, sessionId, turnCount, previewLength }: ConversationViewportOptions) {
  const scrollRef = useRef<HTMLDivElement>(null);
  const stickToEnd = useRef(true);
  const shownTurns = useRef(0);

  // Movimento só onde diz algo: a conversa que abre e a fala nova que chega.
  useMotion(scrollRef, () => {
    if (!started) staggerIn('[data-reveal] > *', { duration: MOTION.slow });
  }, [started, sessionId]);

  useMotion(scrollRef, () => {
    const turns = scrollRef.current?.querySelectorAll('[data-turn]') ?? [];
    const added = Math.min(turns.length - shownTurns.current, 6);
    shownTurns.current = turns.length;
    if (added > 0) staggerIn(Array.from(turns).slice(-added));
  }, [turnCount, sessionId]);

  useEffect(() => {
    const element = scrollRef.current;
    if (!element || typeof element.scrollTo !== 'function') return;
    // Sem conversa, a tela começa do topo; com conversa, vai para a última fala.
    if (!started) {
      stickToEnd.current = true;
      element.scrollTo({ top: 0 });
      return;
    }
    if (!stickToEnd.current) return;
    element.scrollTo({
      top: element.scrollHeight,
      behavior: motionAllowed() && previewLength === 0 ? 'smooth' : 'auto'
    });
  }, [started, turnCount, previewLength, sessionId]);

  const onScroll = (element: HTMLElement) => {
    stickToEnd.current = element.scrollHeight - element.scrollTop - element.clientHeight < 80;
  };

  return { scrollRef, onScroll };
}
