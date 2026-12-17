import { Breadcrumb } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import type { Crumb } from './PageHeader';
import styles from './PageHeader.module.scss';

export function TrailNav({ trail }: { trail: readonly Crumb[] }) {
  if (trail.length === 0) return null;

  return (
    <Breadcrumb
      aria-label="Trilha de navegação"
      links={trail.map((crumb) => ({ url: crumb.to ?? '', title: crumb.label }))}
    />
  );
}

/**
 * Só os níveis acima da tela, todos como link: a tela é o título que vem logo depois, então nenhum dos níveis é "a página
 * atual" (o `Breadcrumb` do kit sempre trata o último assim, sem link).
 */
export function ParentsNav({ parents }: { parents: readonly Crumb[] }) {
  if (parents.length === 0) return null;

  return (
    <nav aria-label="Trilha de navegação" className={styles.parents}>
      <ol>
        {parents.map((crumb) => (
          <li key={crumb.label}>{crumb.to ? <Link to={crumb.to}>{crumb.label}</Link> : crumb.label}</li>
        ))}
      </ol>
    </nav>
  );
}
