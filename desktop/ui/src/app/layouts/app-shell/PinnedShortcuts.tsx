import { isWithin } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { BookmarkIcon, Button, Tooltip } from '@mariliz/ui-kit';
import { useEffect, useId, useRef, useState } from 'react';
import { Link, useLocation } from 'react-router';

import styles from './AppShell.module.scss';
import { PINNABLE_SCREENS, type PinnedScreenId } from './pinned-screens';
import { usePinnedScreens } from './use-pinned-screens';

/** Atalhos fixados na barra + menu para escolher quais telas aparecem. */
export function PinnedShortcuts() {
  const { pinned, isPinned, toggle } = usePinnedScreens();
  const [open, setOpen] = useState(false);
  const menuId = useId();
  const wrapRef = useRef<HTMLDivElement>(null);
  const { pathname } = useLocation();

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: MouseEvent) => {
      if (!wrapRef.current?.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  return (
    <div ref={wrapRef} className={styles.pinnedWrap}>
      {pinned.length > 0 ? (
        <ul className={styles.pinned} role="list" aria-label="Atalhos fixados">
          {pinned.map((screen) => (
            <li key={screen.id}>
              <Tooltip title={screen.description} placement="right">
                <Link
                  to={screen.to}
                  className={cn(styles.area, styles.pinnedLink)}
                  aria-current={isWithin(pathname, screen.to) ? 'page' : undefined}
                >
                  <span className={styles.areaIcon} aria-hidden="true">
                    {screen.icon}
                  </span>
                  <span className={styles.areaLabel}>{screen.label}</span>
                </Link>
              </Tooltip>
            </li>
          ))}
        </ul>
      ) : null}
      <Tooltip title="Escolher atalhos na barra" placement="right">
        <Button
          type="button"
          variant="text"
          color="inherit"
          className={cn(styles.area, styles.pinnedManage)}
          aria-expanded={open}
          aria-controls={menuId}
          onClick={() => setOpen((value) => !value)}
        >
          <span className={styles.areaIcon} aria-hidden="true">
            <BookmarkIcon fontSize="small" />
          </span>
          <span className={styles.areaLabel}>Atalhos</span>
        </Button>
      </Tooltip>
      {open ? (
        <div id={menuId} className={styles.pinnedMenu} role="dialog" aria-label="Fixar telas na barra">
          <p className={styles.pinnedMenuTitle}>Fixe ferramentas na barra</p>
          <ul className={styles.pinnedMenuList} role="list">
            {PINNABLE_SCREENS.map((screen) => (
              <PinnedMenuRow
                key={screen.id}
                screen={screen}
                active={isPinned(screen.id)}
                onToggle={() => toggle(screen.id as PinnedScreenId)}
              />
            ))}
          </ul>
        </div>
      ) : null}
    </div>
  );
}

function PinnedMenuRow({
  screen,
  active,
  onToggle
}: {
  screen: (typeof PINNABLE_SCREENS)[number];
  active: boolean;
  onToggle: () => void;
}) {
  return (
    <li>
      <button type="button" className={styles.pinnedMenuRow} onClick={onToggle}>
        <span className={styles.pinnedMenuIcon} aria-hidden="true">
          {screen.icon}
        </span>
        <span className={styles.pinnedMenuText}>
          <span className={styles.pinnedMenuLabel}>{screen.label}</span>
          <span className={styles.pinnedMenuHint}>{screen.description}</span>
        </span>
        <BookmarkIcon
          fontSize="small"
          className={cn(styles.pinnedMenuPin, active && styles.pinnedMenuPinActive)}
          aria-hidden="true"
        />
        <span className="visually-hidden">{active ? 'Fixado' : 'Não fixado'}</span>
      </button>
    </li>
  );
}
