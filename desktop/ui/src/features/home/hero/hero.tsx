import { FolderIcon } from '@mariliz/ui-kit';

import styles from './hero.module.scss';

interface HeroProps {
  projectName?: string | null;
  meta?: string | null;
}

export function Hero({ projectName = null, meta = null }: HeroProps) {
  return (
    <header className={styles.hero}>
      {projectName ? (
        <p className={styles.project} aria-label={`Projeto aberto: ${projectName}`}>
          <FolderIcon fontSize="small" aria-hidden="true" />
          {projectName}
        </p>
      ) : null}
      <h1 className={styles.title}>O que você quer realizar?</h1>
      <p className={styles.lead}>
        Nada muda no seu projeto sem a sua aprovação.
        {projectName ? null : ' Escolha um atalho ou descreva um pedido abaixo.'}
      </p>
      {meta ? <p className={styles.meta}>{meta}</p> : null}
    </header>
  );
}
