import { areaLabel, useLocale } from '@/shared/i18n';
import { CountBadge, Tooltip } from '@mariliz/ui-kit';
import { Link, useLocation } from 'react-router';
import { AreaPanel } from './AreaPanel';
import styles from './AppShell.module.scss';
import { SETTINGS_AREA, WORK_AREAS, type AreaId, type NavArea, type NavItem } from './navigation';
import { ToolsMenu } from './ToolsMenu';

interface ActivityBarProps {
  current: AreaId | null;
  /** Aviso por área: Operações (execuções) e Inteligência (conexões). */
  notices?: Partial<Record<AreaId, NavItem['activity']>>;
  /** Telas da área aberta, aninhadas sob o link dela. Só quando a sidebar está expandida. */
  embedPanel?: {
    area: NavArea;
    badges?: Readonly<Record<string, NavItem['activity']>>;
    onDismiss: () => void;
  };
}

/** As áreas do aplicativo. A área aberta mostra as telas dela logo abaixo, na mesma sidebar. */
export function ActivityBar({ current, notices, embedPanel }: ActivityBarProps) {
  const entry = (area: NavArea) => (
    <li key={area.id} data-nav-accent={area.id}>
      <AreaLink area={area} active={area.id === current} activity={notices?.[area.id]} />
      {embedPanel && embedPanel.area.id === area.id ? (
        <AreaPanel
          area={embedPanel.area}
          badges={embedPanel.badges}
          nested
          overlay={false}
          onDismiss={embedPanel.onDismiss}
        />
      ) : null}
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
