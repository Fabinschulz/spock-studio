import { paths } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import styles from './home-quick-actions.module.scss';

/**
 * Atalhos curtos sob a grade de intenções: preparar a IA e conectar ferramentas sem competir com o composer.
 * Não iniciam trabalho; só levam à tela certa.
 */
export function HomeQuickActions() {
  const titleId = useId();

  return (
    <nav className={styles.nav} aria-labelledby={titleId}>
      <h2 id={titleId} className={styles.title}>
        Preparar o Spock Studio
      </h2>
      <ul className={styles.list} role="list">
        <li>
          <Button variant="outlined" color="inherit" href={paths.connectionsModels}>
            Preparar minha IA
          </Button>
        </li>
        <li>
          <Button variant="outlined" color="inherit" href={paths.integrations}>
            Conectar ferramentas
          </Button>
        </li>
        <li>
          <Button variant="outlined" color="inherit" href={paths.review}>
            Ver o que revisar
          </Button>
        </li>
      </ul>
    </nav>
  );
}
