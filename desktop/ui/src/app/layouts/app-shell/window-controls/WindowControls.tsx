import { cn } from '@/shared/utils';
import { useEffect, useState, type ReactNode } from 'react';

import styles from './WindowControls.module.scss';
import { windowApi } from './window-api';

const GLYPH = { width: 10, height: 10, viewBox: '0 0 10 10', fill: 'none', stroke: 'currentColor', strokeWidth: 1 };

const icons = {
  minimize: (
    <svg {...GLYPH} aria-hidden="true">
      <path d="M0 5.5h10" />
    </svg>
  ),
  maximize: (
    <svg {...GLYPH} aria-hidden="true">
      <rect x="0.5" y="0.5" width="9" height="9" rx="1.5" />
    </svg>
  ),
  restore: (
    <svg {...GLYPH} aria-hidden="true">
      <path d="M2.5 2.5V1.5a1 1 0 0 1 1-1h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-1" />
      <rect x="0.5" y="2.5" width="7" height="7" rx="1.5" />
    </svg>
  ),
  close: (
    <svg {...GLYPH} aria-hidden="true">
      <path d="M0.5 0.5l9 9M9.5 0.5l-9 9" />
    </svg>
  )
};

interface ControlProps {
  label: string;
  danger?: boolean;
  onClick: () => void;
  children: ReactNode;
}

function Control({ label, danger, onClick, children }: ControlProps) {
  return (
    <button
      type="button"
      className={cn(styles.control, danger && styles.danger)}
      aria-label={label}
      title={label}
      onClick={onClick}
    >
      {children}
    </button>
  );
}

/** Minimizar, maximizar/restaurar e fechar: a janela não tem moldura nativa, então os botões são nossos. */
export function WindowControls() {
  const [maximized, setMaximized] = useState(false);

  useEffect(() => {
    let active = true;
    let stop: (() => void) | undefined;
    const sync = () => {
      windowApi
        .isMaximized()
        .then((value) => active && setMaximized(value))
        .catch(() => undefined);
    };
    sync();
    windowApi
      .onResized(sync)
      .then((unlisten) => {
        if (active) stop = unlisten;
        else unlisten();
      })
      .catch(() => undefined);
    return () => {
      active = false;
      stop?.();
    };
  }, []);

  const run = (action: () => Promise<void>) => () => {
    action().catch(() => undefined);
  };

  return (
    <div className={styles.controls} role="group" aria-label="Controles da janela">
      <Control label="Minimizar" onClick={run(windowApi.minimize)}>
        {icons.minimize}
      </Control>
      <Control label={maximized ? 'Restaurar' : 'Maximizar'} onClick={run(windowApi.toggleMaximize)}>
        {maximized ? icons.restore : icons.maximize}
      </Control>
      <Control label="Fechar" danger onClick={run(windowApi.close)}>
        {icons.close}
      </Control>
    </div>
  );
}
