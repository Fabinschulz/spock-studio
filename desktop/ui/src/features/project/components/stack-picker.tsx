import { LayersIcon, WorkflowIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { cn } from '@/shared/utils';

import type { StackChoice, StackOption } from '../domain/catalog-stacks';
import styles from './stack-picker.module.scss';

const STROKE = {
  fill: 'none',
  stroke: 'currentColor',
  strokeWidth: 1.5,
  strokeLinecap: 'round',
  strokeLinejoin: 'round'
} as const;

/** Marcas simples e de uma cor só, desenhadas aqui: leem bem no tema escuro e não dependem de logotipo de terceiros. */
function StackMark({ id }: { id: string }): ReactNode {
  switch (id) {
    case 'react':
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
        <g {...STROKE}>
          <path d="M12 2.5 3.5 5.5l1.3 11.2L12 21.5l7.2-4.8 1.3-11.2z" />
          <path d="M8.6 16.2 12 8l3.4 8.2M9.8 13.4h4.4" />
        </g>
      );
    case 'dotnet':
      return (
        <text x="12" y="15.2" textAnchor="middle" fontSize="8.6" fontWeight="700" fill="currentColor" stroke="none">
          .NET
        </text>
      );
    case 'javascript':
      return (
        <g>
          <rect x="3" y="3" width="18" height="18" rx="3.5" {...STROKE} />
          <text x="12" y="15.6" textAnchor="middle" fontSize="8.6" fontWeight="700" fill="currentColor" stroke="none">
            JS
          </text>
        </g>
      );
    default:
      return <WorkflowIcon />;
  }
}

function StackIcon({ id }: { id: string }) {
  if (id === 'all') return <LayersIcon />;
  if (id === 'general') return <WorkflowIcon />;
  return (
    <svg viewBox="0 0 24 24" focusable="false">
      <StackMark id={id} />
    </svg>
  );
}

export interface StackPickerEntry extends StackOption {
  count: number;
  /** A stack aparece no projeto aberto. */
  detected: boolean;
}

/**
 * A faixa de stacks da Biblioteca: escolher uma deixa só o que o Harness oferece para ela. Os botões são um grupo de
 * escolha única; a contagem e a marca "No projeto" ajudam a achar a stack que importa sem ler a lista inteira.
 */
export function StackPicker({
  options,
  value,
  onChange
}: {
  options: readonly StackPickerEntry[];
  value: StackChoice;
  onChange: (choice: StackChoice) => void;
}) {
  return (
    <div role="group" aria-label="Filtrar por stack" className={styles.picker}>
      {options.map((option) => {
        const selected = option.id === value;
        return (
          <button
            key={option.id}
            type="button"
            aria-pressed={selected}
            className={cn(styles.option, selected && styles.selected)}
            onClick={() => onChange(option.id)}
          >
            <span className={styles.icon} aria-hidden="true">
              <StackIcon id={option.id} />
            </span>
            <span className={styles.text}>
              <span className={styles.label}>{option.label}</span>
              {option.detected ? <span className={styles.detected}>No projeto</span> : null}
            </span>
            <span className={styles.count} aria-label={`${option.count} capacidades`}>
              {option.count}
            </span>
          </button>
        );
      })}
    </div>
  );
}
