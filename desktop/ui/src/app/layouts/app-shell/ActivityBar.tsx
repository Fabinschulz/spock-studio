import { areaLabel, useLocale } from '@/shared/i18n';
import { CountBadge, Tooltip } from '@mariliz/ui-kit';
import { Link, useLocation } from 'react-router';
import styles from './AppShell.module.scss';
import { SETTINGS_AREA, WORK_AREAS, type AreaId, type NavArea, type NavItem } from './navigation';
import { ToolsMenu } from './ToolsMenu';

interface ActivityBarProps {
  current: AreaId | null;
  /** Aviso por área: Operações (execuções) e Inteligência (conexões). */
  notices?: Partial<Record<AreaId, NavItem['activity']>>;
}

/** Barra de áreas: ícone + nome. As telas da área aberta ficam no painel ao lado (expandir/recolher). */
export function ActivityBar({ current, notices }: ActivityBarProps) {
  const entry = (area: NavArea) => (
    <li key={area.id} data-nav-accent={area.id}>
      <AreaLink area={area} active={area.id === current} activity={notices?.[area.id]} />
    </li>
  );

  return (
    <nav aria-label="Navegação principal" className={styles.areasNav}>
      <ul className={styles.areas} role="list">
        {WORK_AREAS.map(entry)}
      </ul>
      <div className={styles.areasFoot}>
        <ToolsMenu />
        <ul className={styles.areas} role="list">
          {entry(SETTINGS_AREA)}
        </ul>
      </div>
    </nav>
  );
}

function AreaLink({ area, active, activity }: { area: NavArea; active: boolean; activity?: NavItem['activity'] }) {
  const { pathname } = useLocation();
  const { t } = useLocale();
  const label = areaLabel(area.id, area.label, t);

  return (
    <Tooltip title={area.description} placement="right">
      <Link
        to={area.to}
        className={styles.area}
        // Dentro da área mas noutra tela dela, o link marca o conjunto, não a página.
        aria-current={active ? (pathname === area.to ? 'page' : 'true') : undefined}
      >
        <span className={styles.areaIcon} aria-hidden="true">
          {area.icon}
        </span>
        <span className={styles.areaLabel}>{label}</span>
        {activity ? (
          <CountBadge className={styles.areaBadge} count={activity.text} label={activity.label} tone={activity.tone} />
        ) : null}
      </Link>
    </Tooltip>
  );
}
