import { Disclosure } from '@/shared/components';
import { FolderIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { greetingFor } from './greeting';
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
  projectPath?: string | null;
  meta?: string | null;
  actions?: ReactNode;
  now?: Date;
}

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
          {projectName
            ? 'Peça aqui. A faixa abaixo mostra se a inteligência está pronta.'
            : 'Abra um projeto para pedir com contexto.'}
        </p>
        <Disclosure summary="Como funcionam pedidos e aprovações">
          Nada muda no seu projeto sem a sua aprovação. Quando uma execução precisa de você, ela aparece na fila abaixo,
          com um botão Revisar até a tela certa.
          {projectName ? null : ' Sem projeto aberto, o pedido ainda pode orientar, mas o trabalho fica limitado.'}
        </Disclosure>
        {meta ? <p className={styles.meta}>{meta}</p> : null}
      </div>
    </header>
  );
}
