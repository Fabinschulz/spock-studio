import { NeuralBackdrop } from '@/shared/motion';
import type { ReactNode } from 'react';

import styles from './home-header.module.scss';

export interface HomeWorkspaceFacts {
  harness: boolean | null;
  model: boolean | null;
  agent: boolean | null;
  connections: boolean | null;
  awaitingApproval?: number | null;
  running?: number | null;
}

interface HomeHeaderProps {
  /** De qual projeto é a conversa: o seletor de projeto. */
  project: ReactNode;
  /** À direita: nova conversa e a lista de conversas. */
  actions?: ReactNode;
  /** Título da conversa aberta, quando ela já tem um. */
  conversationTitle?: string | null;
}

/** Uma barra só, compacta: o resto da Home é a conversa. */
export function HomeHeader({ project, actions, conversationTitle = null }: HomeHeaderProps) {
  return (
    <header className={styles.bar}>
      <div className={styles.start}>
        {project}
        {conversationTitle ? (
          <p className={styles.conversation}>
            <span className="visually-hidden">Conversa: </span>
            {conversationTitle}
          </p>
        ) : null}
      </div>
      {actions ? <div className={styles.actions}>{actions}</div> : null}
    </header>
  );
}

interface ConversationWelcomeProps {
  projectName: string | null;
  /** O que vem abaixo do convite (atalhos do perfil, projetos recentes). */
  children?: ReactNode;
}

/**
 * O convite da conversa vazia, sobre uma rede neural que se vê sem disputar com o texto (mais apagada atrás dele). Some na
 * primeira mensagem: a conversa ocupa o espaço e a rede sai junto (o componente desmonta, e o relógio e os ouvintes dela com
 * ele). Com movimento reduzido a rede nem existe.
 */
export function ConversationWelcome({ projectName, children }: ConversationWelcomeProps) {
  return (
    <div className={styles.stage}>
      <NeuralBackdrop
        className={styles.backdrop}
        reducedMotion="off"
        intensity={0.8}
        maxNodes={26}
        maxFps={24}
        fadeIn
      />
      <div className={styles.welcome} data-reveal>
        <h1 className={styles.title}>O que vamos construir hoje?</h1>
        <p className={styles.lead}>
          {projectName
            ? `Descreva o que precisa. O Spock usa o contexto de ${projectName} para ajudar.`
            : 'Abra um projeto para pedir com contexto.'}
        </p>
        {children}
      </div>
    </div>
  );
}
