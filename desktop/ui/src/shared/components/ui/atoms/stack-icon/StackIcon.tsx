import { AppIcon } from '../app-icon';
import { cn } from '@/shared/utils';

import type { ReactNode } from 'react';

import styles from './StackIcon.module.scss';

const STROKE = {
  fill: 'none',
  stroke: 'currentColor',
  strokeWidth: 1.5,
  strokeLinecap: 'round',
  strokeLinejoin: 'round'
} as const;

/**
 * Marcas simples por stack: a tinta vem de `currentColor` (o tile define a cor).
 * Sem logotipo de terceiros; leem bem no tema escuro.
 */
function StackMark({ id }: { id: string }): ReactNode {
  switch (id) {
    case 'react':
    case 'nextjs':
      return (
        <g {...STROKE} strokeWidth={1.3}>
          <ellipse cx="12" cy="12" rx="10" ry="4" />
          <ellipse cx="12" cy="12" rx="10" ry="4" transform="rotate(60 12 12)" />
          <ellipse cx="12" cy="12" rx="10" ry="4" transform="rotate(120 12 12)" />
          <circle cx="12" cy="12" r="1.5" fill="currentColor" stroke="none" />
        </g>
      );
    case 'angular':
      return (
        <g>
          <path
            d="M12 2.5 3.5 5.5l1.3 11.2L12 21.5l7.2-4.8 1.3-11.2z"
            fill="currentColor"
            fillOpacity={0.18}
            stroke="currentColor"
            strokeWidth={1.5}
            strokeLinejoin="round"
          />
          <path d="M8.6 16.2 12 8l3.4 8.2M9.8 13.4h4.4" {...STROKE} />
        </g>
      );
    case 'dotnet':
      return (
        <g>
          <rect x="2.5" y="5" width="19" height="14" rx="3" fill="currentColor" fillOpacity={0.18} stroke="none" />
          <text x="12" y="15.2" textAnchor="middle" fontSize="8.2" fontWeight="700" fill="currentColor" stroke="none">
            .NET
          </text>
        </g>
      );
    case 'javascript':
      return (
        <g>
          <rect x="3" y="3" width="18" height="18" rx="3.5" fill="currentColor" stroke="none" />
          <text x="12" y="15.8" textAnchor="middle" fontSize="8.6" fontWeight="700" fill="#1a1a1a" stroke="none">
            JS
          </text>
        </g>
      );
    case 'node':
      return (
        <g {...STROKE}>
          <path d="M12 2.8 19.5 7v10L12 21.2 4.5 17V7z" fill="currentColor" fillOpacity={0.18} />
          <path d="M12 8.2v7.6M9.2 10.2 12 8.2l2.8 2M9.2 13.8 12 15.8l2.8-2" />
        </g>
      );
    case 'python':
      return (
        <g {...STROKE}>
          <path
            d="M9.2 4.5h5.6c1.7 0 2.7 1 2.7 2.7v3.1H12c-1.8 0-3.2 1.2-3.2 3V16c0 1.6-1.1 2.5-2.6 2.5H5.5V12c0-4.2 1.8-7.5 3.7-7.5z"
            fill="currentColor"
            fillOpacity={0.18}
          />
          <path d="M14.8 19.5H9.2c-1.7 0-2.7-1-2.7-2.7v-3.1H12c1.8 0 3.2-1.2 3.2-3V8c0-1.6 1.1-2.5 2.6-2.5h.7V12c0 4.2-1.8 7.5-3.7 7.5z" />
          <circle cx="10.2" cy="7.2" r="0.9" fill="currentColor" stroke="none" />
          <circle cx="13.8" cy="16.8" r="0.9" fill="currentColor" stroke="none" />
        </g>
      );
    case 'java':
      return (
        <g {...STROKE}>
          <path d="M8.5 14.5c1.8 1.1 5.2 1.1 7 0" />
          <path d="M7.8 16.8c2.2 1.3 6.2 1.3 8.4 0" />
          <path d="M12 5.5c-1.2 1.6.4 2.8-.4 4.4-.7 1.3-2.4.9-2.4 2.4 0 1.6 2.1 2.2 4.8 2.2s4.8-.6 4.8-2.2c0-1.5-1.7-1.1-2.4-2.4-.8-1.6.8-2.8-.4-4.4" />
          <path d="M6.5 19.2h11" />
        </g>
      );
    case 'go':
      return (
        <g>
          <rect
            x="2.5"
            y="7"
            width="19"
            height="10"
            rx="5"
            fill="currentColor"
            fillOpacity={0.18}
            stroke="currentColor"
            strokeWidth={1.5}
          />
          <text x="12" y="14.2" textAnchor="middle" fontSize="7.5" fontWeight="700" fill="currentColor" stroke="none">
            Go
          </text>
        </g>
      );
    case 'rust':
      return (
        <g {...STROKE}>
          <circle cx="12" cy="12" r="7.5" fill="currentColor" fillOpacity={0.18} />
          <circle cx="12" cy="12" r="3.2" />
          <path d="M12 4.5v2.2M12 17.3v2.2M4.5 12h2.2M17.3 12h2.2M6.7 6.7l1.6 1.6M15.7 15.7l1.6 1.6M17.3 6.7l-1.6 1.6M8.3 15.7l-1.6 1.6" />
        </g>
      );
    case 'flutter':
      return (
        <g {...STROKE}>
          <path d="M5.5 13.5 14 5h5.5L8.5 16z" fill="currentColor" fillOpacity={0.22} />
          <path d="M14 19 8.5 13.5 11.5 10.5 20 19z" fill="currentColor" fillOpacity={0.45} stroke="none" />
          <path d="M8.5 13.5 11.5 16.5 14 14" />
        </g>
      );
    case 'php':
      return (
        <g>
          <ellipse
            cx="12"
            cy="12"
            rx="10"
            ry="6.5"
            fill="currentColor"
            fillOpacity={0.18}
            stroke="currentColor"
            strokeWidth={1.5}
          />
          <text x="12" y="14.2" textAnchor="middle" fontSize="7" fontWeight="700" fill="currentColor" stroke="none">
            PHP
          </text>
        </g>
      );
    case 'ruby':
      return (
        <g {...STROKE}>
          <path d="M12 3.5 19.5 8.5v7L12 20.5 4.5 15.5v-7z" fill="currentColor" fillOpacity={0.18} />
          <path d="M12 3.5 15.5 12 12 20.5 8.5 12z" />
        </g>
      );
    default:
      return <AppIcon name="routine" size="inherit" />;
  }
}

export function StackGlyph({ id }: { id: string }) {
  if (id === 'all') return <AppIcon name="architecture" size="inherit" />;
  if (id === 'general') return <AppIcon name="routine" size="inherit" />;
  return (
    <svg viewBox="0 0 24 24" focusable="false" aria-hidden="true">
      <StackMark id={id} />
    </svg>
  );
}

export interface StackIconProps {
  /** Id da stack (`dotnet`, `react`, `python`...) ou `all` / `general`. */
  id: string;
  className?: string;
}

/** Ícone de stack com tile e tinta reconhecível; decorativo. */
export function StackIcon({ id, className }: StackIconProps) {
  return (
    <span className={cn(styles.tile, className)} data-stack={id} aria-hidden="true">
      <StackGlyph id={id} />
    </span>
  );
}
