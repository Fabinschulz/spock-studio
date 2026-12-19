import { cn } from '@/shared/utils';

import styles from './ActorMark.module.scss';

export type Actor = 'spock' | 'agent' | 'check' | 'proven' | 'person';

const ACTOR: Record<Actor, { glyph: string; label: string }> = {
  spock: { glyph: '◆', label: 'Spock' },
  agent: { glyph: '◇', label: 'Agente externo' },
  check: { glyph: '▣', label: 'Verificação' },
  proven: { glyph: '✓', label: 'Comprovado' },
  person: { glyph: '○', label: 'Você' }
};

export interface ActorMarkProps {
  actor: Actor;
  /** Troca o nome padrão do ator ("Claude Code" no lugar de "Agente externo"). */
  label?: string;
  className?: string;
}

/**
 * Quem fez o quê: glifo, cor e nome juntos, nunca só a cor. Só o Spock leva a cor da marca; o agente externo é sempre o contorno cinza,
 * e "Comprovado" é reservado ao que tem evidência registrada, nunca a opinião de modelo.
 */
export function ActorMark({ actor, label, className }: ActorMarkProps) {
  const { glyph, label: name } = ACTOR[actor];
  return (
    <span className={cn(styles.mark, styles[actor], className)} data-actor={actor}>
      <span className={styles.glyph} aria-hidden="true">
        {glyph}
      </span>
      {label ?? name}
    </span>
  );
}
