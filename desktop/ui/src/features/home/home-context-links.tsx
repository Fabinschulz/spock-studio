import { paths } from '@/shared/routing';
import { ChartBarIcon, InfoIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './home-context-links.module.scss';

export function HomeContextLinks({ hasProject }: { hasProject: boolean }) {
  if (!hasProject) return null;

  return (
    <nav className={styles.row} aria-label="Contexto do projeto">
      <Link to={paths.projectKnowledge} className={styles.pill}>
        <InfoIcon fontSize="small" aria-hidden="true" />
        Revisar contexto
      </Link>
      <Link to={paths.timeline} className={styles.pill}>
        <ChartBarIcon fontSize="small" aria-hidden="true" />
        Linha do tempo
      </Link>
    </nav>
  );
}
