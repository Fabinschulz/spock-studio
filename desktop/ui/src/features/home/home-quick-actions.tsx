import { paths } from '@/shared/routing';
import { CloudIcon, PlugIcon, ReloadIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './home-quick-actions.module.scss';

const LINKS = [
  { to: paths.connectionsModels, label: 'Preparar minha IA', icon: <CloudIcon /> },
  { to: paths.integrations, label: 'Conectar ferramentas', icon: <PlugIcon /> },
  { to: paths.runs, label: 'Ver automações', icon: <ReloadIcon /> }
] as const;

export function HomeQuickActions() {
  return (
    <nav className={styles.row} aria-label="Atalhos do Início">
      {LINKS.map((link) => (
        <Link key={link.to} to={link.to} className={styles.pill}>
          <span className={styles.icon} aria-hidden="true">
            {link.icon}
          </span>
          {link.label}
        </Link>
      ))}
    </nav>
  );
}
