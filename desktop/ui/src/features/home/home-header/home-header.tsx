import { FolderIcon } from '@mariliz/ui-kit';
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
  projectName?: string | null;
  /** O que fica à direita da barra: o estado do projeto e o acesso ao histórico, sob demanda. */
  actions?: ReactNode;
}

/** O que a Home mostra de permanente: de qual projeto é a conversa e uma pergunta. O resto abre sob pedido. */
export function HomeHeader({ projectName = null, actions }: HomeHeaderProps) {
  return (
    <header className={styles.header}>
      <div className={styles.bar}>
        <p className={styles.workspace}>
          <FolderIcon fontSize="small" aria-hidden="true" />
          {projectName ? (
            <>
              <span className="visually-hidden">Projeto aberto: </span>
              <span className={styles.name}>{projectName}</span>
            </>
          ) : (
            <span className={styles.none}>Nenhum projeto aberto</span>
          )}
        </p>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
      <div className={styles.heading}>
        <h1 className={styles.title}>O que vamos construir hoje?</h1>
        <p className={styles.lead}>
          {projectName
            ? `Descreva o que precisa. O Spock usa o contexto de ${projectName} para ajudar.`
            : 'Abra um projeto para pedir com contexto.'}
        </p>
      </div>
    </header>
  );
}
