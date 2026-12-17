import { areaLabel, useLocale } from '@/shared/i18n';
import { CountBadge, Tooltip } from '@mariliz/ui-kit';
import { Link, useLocation } from 'react-router';

import styles from './AppShell.module.scss';
import type { AreaId, NavArea, NavItem } from './navigation';

interface ActivityBarProps {
  /** As áreas de trabalho que os perfis escolhidos veem, na ordem do menu. */
  areas: readonly NavArea[];
  settings: NavArea;
  current: AreaId | null;
  /** Aviso por área: o do item dela que tem um (execuções, o que espera revisão, conexões a corrigir). */
  notices?: Partial<Record<AreaId, NavItem['activity']>>;
}

/**
 * Barra de áreas só com ícones. O nome de cada área é o nome acessível do link e aparece como dica ao passar o mouse ou
 * chegar pelo teclado; a área aberta se marca pela forma (fundo e filete), não só pela cor.
 */
export function ActivityBar({ areas, settings, current, notices }: ActivityBarProps) {
  const entry = (area: NavArea) => (
    <li key={area.id} data-nav-accent={area.id}>
      <AreaLink area={area} active={area.id === current} activity={notices?.[area.id]} />
    </li>
  );

  return (
    <nav aria-label="Navegação principal" className={styles.areasNav}>
      <ul className={styles.areas} role="list">
        {areas.map(entry)}
      </ul>
      <div className={styles.areasFoot}>
        <ul className={styles.areas} role="list">
          {entry(settings)}
        </ul>
      </div>
    </nav>
  );
}

function AreaLink({ area, active, activity }: { area: NavArea; active: boolean; activity?: NavItem['activity'] }) {
  const { pathname } = useLocation();
  const { t } = useLocale();
  const label = areaLabel(area.id, area.label, t);
  // O aviso entra no nome: quem ouve o menu sabe que há algo esperando sem precisar abrir a área.
  const name = activity ? `${label} (${activity.label})` : label;

  return (
    <Tooltip title={label} placement="right" enterDelay={250}>
      <Link
        to={area.to}
        className={styles.area}
        aria-label={name}
        // Dentro da área mas noutra tela dela, o link marca o conjunto, não a página.
        aria-current={active ? (pathname === area.to ? 'page' : 'true') : undefined}
      >
        <span className={styles.areaIcon} aria-hidden="true">
          {area.icon}
        </span>
        {activity ? (
          <CountBadge className={styles.areaBadge} count={activity.text} label={activity.label} tone={activity.tone} />
        ) : null}
      </Link>
    </Tooltip>
  );
}
