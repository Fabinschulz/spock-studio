import { paths } from '@/shared/routing';
import { useId } from 'react';
import { Link } from 'react-router';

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
          <Link to={paths.connectionsModels} className={styles.action}>
            Preparar minha IA
          </Link>
        </li>
        <li>
          <Link to={paths.integrations} className={styles.action}>
            Conectar ferramentas
          </Link>
        </li>
        <li>
          <Link to={paths.review} className={styles.action}>
            Ver o que revisar
          </Link>
        </li>
      </ul>
    </nav>
  );
}
