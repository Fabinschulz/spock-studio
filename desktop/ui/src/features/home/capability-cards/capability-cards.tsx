import { ASK_STARTERS, type AskStarter } from '@/features/ask';
import { ActionCard } from '@/shared/components/ui';
import { BoardIcon, ChartBarIcon, ChatIcon, ListViewRectangleIcon } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';

import styles from './capability-cards.module.scss';

const icons: Record<AskStarter['kind'], ReactNode> = {
  request: <ListViewRectangleIcon />,
  agent: <ChatIcon />,
  assistant: <ChartBarIcon />,
  idea: <BoardIcon />
};

interface CapabilityCardsProps {
  /** Quem tem a entrada de pedidos a preenche: o cartão não sabe onde ela está. */
  onPick: (starter: AskStarter) => void;
}

/** O que o Spock Studio faz, em quatro atalhos que viram um pedido pronto para editar. Nenhum deles inicia nada. */
export function CapabilityCards({ onPick }: CapabilityCardsProps) {
  const titleId = useId();

  return (
    <section className={styles.section} aria-labelledby={titleId}>
      <h2 id={titleId} className={styles.title}>
        Exemplos para começar
      </h2>
      <ul className={styles.grid} role="list">
        {ASK_STARTERS.map((starter) => (
          <li key={starter.kind}>
            <ActionCard
              title={starter.title}
              description={starter.description}
              icon={icons[starter.kind]}
              compact
              onClick={() => onPick(starter)}
            />
          </li>
        ))}
      </ul>
    </section>
  );
}
