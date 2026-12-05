import { isWithin } from '@/shared/routing';
import { cn } from '@/shared/utils';
import { AppsIcon, Button, PinIcon, Tooltip } from '@mariliz/ui-kit';
import { useEffect, useId, useRef, useState, type CSSProperties } from 'react';
import { Link, useLocation } from 'react-router';

import styles from './AppShell.module.scss';
import { PINNABLE_SCREENS, type PinnableScreen } from './pinned-screens';
import { usePinnedScreens } from './use-pinned-screens';

/** Ferramentas fixadas na barra e o menu que lista todas: a barra só ganha o que a pessoa escolhe fixar. */
export function ToolsMenu() {
  const { pinned, isPinned, toggle } = usePinnedScreens();
  const [open, setOpen] = useState(false);
  // A barra rola e corta o que sai dela: o menu é `fixed`, ao lado do botão, e a posição vem da medida dele ao abrir.
  const [anchor, setAnchor] = useState<CSSProperties>({});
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
    <div ref={wrapRef} className={styles.toolsWrap}>
      {pinned.length > 0 ? (
        <ul className={styles.areas} role="list" aria-label="Ferramentas fixadas">
          {pinned.map((screen) => (
            <li key={screen.id}>
              <Tooltip title={screen.description} placement="right">
                <Link
                  to={screen.to}
                  className={styles.area}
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
      <Tooltip title="Todas as ferramentas do Spock" placement="right">
        <Button
          type="button"
          variant="text"
          color="inherit"
          className={styles.area}
          aria-expanded={open}
          aria-haspopup="dialog"
          aria-controls={open ? menuId : undefined}
          onClick={(event) => {
            const box = event.currentTarget.getBoundingClientRect();
            setAnchor({ left: box.right + 8, bottom: window.innerHeight - box.bottom });
            setOpen((value) => !value);
          }}
        >
          <span className={styles.areaIcon} aria-hidden="true">
            <AppsIcon fontSize="small" />
          </span>
          <span className={styles.areaLabel}>Ferramentas</span>
        </Button>
      </Tooltip>
      {open ? (
        <div id={menuId} className={styles.toolsMenu} style={anchor} role="dialog" aria-label="Ferramentas">
          <p className={styles.toolsMenuTitle}>Fixe suas ferramentas na barra</p>
          <ul className={styles.toolsMenuList} role="list">
            {PINNABLE_SCREENS.map((screen) => (
              <ToolRow
                key={screen.id}
                screen={screen}
                pinned={isPinned(screen.id)}
                onToggle={() => toggle(screen.id)}
                onOpen={() => setOpen(false)}
              />
            ))}
          </ul>
        </div>
      ) : null}
    </div>
  );
}

function ToolRow({
  screen,
  pinned,
  onToggle,
  onOpen
}: {
  screen: PinnableScreen;
  pinned: boolean;
  onToggle: () => void;
  onOpen: () => void;
}) {
  return (
    <li className={styles.toolsRow}>
      <Link to={screen.to} className={styles.toolsRowLink} onClick={onOpen}>
        <span className={styles.toolsRowIcon} aria-hidden="true">
          {screen.icon}
        </span>
        <span className={styles.toolsRowText}>
          <span className={styles.toolsRowLabel}>{screen.label}</span>
          <span className={styles.toolsRowHint}>{screen.description}</span>
        </span>
      </Link>
      <button
        type="button"
        className={cn(styles.toolsRowPin, pinned && styles.toolsRowPinActive)}
        aria-pressed={pinned}
        aria-label={`Fixar ${screen.label} na barra`}
        onClick={onToggle}
      >
        <PinIcon fontSize="small" aria-hidden="true" />
      </button>
    </li>
  );
}
