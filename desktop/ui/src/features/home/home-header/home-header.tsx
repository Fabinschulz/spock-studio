import { FolderIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { greetingFor } from './greeting';
import styles from './home-header.module.scss';

interface HomeHeaderProps {
  /** O projeto aberto; sem ele o cabeçalho diz que nenhum está aberto e convida a escolher. */
  projectName?: string | null;
  /** O caminho abreviado pelo host, nunca o completo. Identifica a pasta quando há dois projetos com o mesmo nome. */
  projectPath?: string | null;
  meta?: string | null;
  /** Ações do cabeçalho (abrir ou trocar de projeto), à direita da identificação do projeto. */
  actions?: ReactNode;
  /** O relógio, para o teste fixar a hora da saudação. */
  now?: Date;
}

/** Quem a pessoa é para o Spock agora: a hora, o projeto aberto e o que dá para fazer, numa faixa baixa antes do pedido. */
export function HomeHeader({ projectName = null, projectPath = null, meta = null, actions, now }: HomeHeaderProps) {
  return (
    <header className={styles.header}>
      <div className={styles.bar}>
        <p className={styles.workspace}>
          <FolderIcon fontSize="small" aria-hidden="true" />
          {projectName ? (
            <>
              <span className="visually-hidden">Projeto aberto: </span>
              <span className={styles.name}>{projectName}</span>
              {projectPath ? (
                <span className={styles.path} title={projectPath}>
                  {projectPath}
                </span>
              ) : null}
            </>
          ) : (
            <span className={styles.none}>Nenhum projeto aberto</span>
          )}
        </p>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
      <div className={styles.heading}>
        <p className={styles.greeting}>{greetingFor(now ?? new Date())}</p>
        <h1 className={styles.title}>O que você quer realizar?</h1>
        <p className={styles.lead}>
          Nada muda no seu projeto sem a sua aprovação.
          {projectName ? null : ' Escolha um atalho ou descreva um pedido abaixo.'}
        </p>
        {meta ? <p className={styles.meta}>{meta}</p> : null}
      </div>
    </header>
  );
}
