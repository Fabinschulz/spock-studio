import { ProjectSwitcher } from '@/features/project-selection';
import { ACTIVITY_PANEL_ID } from '@/features/runs';
import { Logo } from '@/shared/components';
import { app } from '@/shared/config/app';
import { pathTo } from '@/shared/routing';
import { Button, CountBadge, HelpCircleIcon, LayoutRightLineIcon, SearchIcon } from '@mariliz/ui-kit';
import { Link } from 'react-router';

import styles from './AppShell.module.scss';
import type { NavItem } from './navigation';
import { shortcutLabel } from './shortcuts/shortcuts';
import { WindowControls } from './window-controls/WindowControls';

export const ACTIVITY_TOGGLE_ID = 'alternar-atividade';

interface AppHeaderProps {
  /** Só dentro do aplicativo desktop a janela é nossa: no navegador quem desenha a moldura é ele. */
  hosted: boolean;
  onSearch: () => void;
  onHelp: () => void;
  activity: { open: boolean; onToggle: () => void; notice?: NavItem['activity'] };
}

/**
 * A barra de título da janela: marca, projeto, busca e atividade, com os botões de janela na ponta. O estado do motor
 * fica só na barra de status, para não aparecer duas vezes. Os vãos da barra arrastam a janela.
 */
export function AppHeader({ hosted, onSearch, onHelp, activity }: AppHeaderProps) {
  return (
    <header className={styles.topbar} data-tauri-drag-region>
      <Link to={pathTo('home')} className={styles.brand} aria-label={`${app.name}, página inicial`}>
        <Logo className={styles.logo} />
        <span className={styles.brandName}>{app.name}</span>
      </Link>
      <ProjectSwitcher />
      <Button
        variant="outlined"
        color="inherit"
        size="small"
        className={styles.search}
        startIcon={<SearchIcon fontSize="small" />}
        onClick={onSearch}
      >
        <span className={styles.searchText}>Ir para tela, pedido ou comando…</span>
        <kbd className={styles.shortcut}>{shortcutLabel('palette')}</kbd>
      </Button>
      <Button
        variant="text"
        color="inherit"
        size="small"
        className={styles.helpButton}
        startIcon={<HelpCircleIcon fontSize="small" />}
        aria-haspopup="dialog"
        onClick={onHelp}
      >
        Ajuda
      </Button>
      <Button
        id={ACTIVITY_TOGGLE_ID}
        variant="text"
        color="inherit"
        size="small"
        className={styles.activityToggle}
        startIcon={<LayoutRightLineIcon fontSize="small" />}
        title="O que espera você e o que está rodando"
        aria-expanded={activity.open}
        aria-controls={activity.open ? ACTIVITY_PANEL_ID : undefined}
        onClick={activity.onToggle}
      >
        Atividade
        {activity.notice ? (
          <CountBadge count={activity.notice.text} label={activity.notice.label} tone={activity.notice.tone} />
        ) : null}
      </Button>
      {hosted ? <WindowControls /> : null}
    </header>
  );
}
