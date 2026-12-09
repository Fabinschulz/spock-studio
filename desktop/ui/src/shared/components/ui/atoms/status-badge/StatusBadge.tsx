import { cn } from '@/shared/utils';
import {
  SeverityErrorIcon,
  SeverityInfoIcon,
  SeverityWarningIcon,
  StatusChip,
  type Tone
} from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './StatusBadge.module.scss';

export interface StatusBadgeProps {
  tone?: Tone;
  /** Ícone que acompanha o texto: o estado nunca depende só da cor. Decorativo, o texto é o nome. */
  icon?: ReactNode;
  /**
   * `chip` (padrão) é a pílula, para quando o estado é a informação principal. `label` é ícone e texto coloridos sem
   * fundo, para linhas densas em que uma pílula por linha viraria ruído.
   */
  variant?: 'chip' | 'label';
  className?: string;
  children: ReactNode;
}

/** O estado em texto, com ícone e tom. Base do `SeverityBadge` e dos selos de situação das telas. */
export function StatusBadge({ tone = 'neutral', icon, variant = 'chip', className, children }: StatusBadgeProps) {
  const content = (
    <>
      {icon ? (
        <span className={styles.icon} aria-hidden="true">
          {icon}
        </span>
      ) : null}
      {children}
    </>
  );
  if (variant === 'label') {
    return <span className={cn(styles.label, styles[tone], className)}>{content}</span>;
  }
  return (
    <StatusChip tone={tone} className={cn(styles.chip, className)}>
      {content}
    </StatusChip>
  );
}

export type Severity = 'high' | 'medium' | 'low';

export const SEVERITY_META: Record<Severity, { tone: Tone; label: string; rank: number }> = {
  high: { tone: 'danger', label: 'Grave', rank: 0 },
  medium: { tone: 'warning', label: 'Atenção', rank: 1 },
  low: { tone: 'info', label: 'Baixa', rank: 2 }
};

const SEVERITY_ICON: Record<Severity, ReactNode> = {
  high: <SeverityErrorIcon fontSize="inherit" />,
  medium: <SeverityWarningIcon fontSize="inherit" />,
  low: <SeverityInfoIcon fontSize="inherit" />
};

export interface SeverityBadgeProps {
  severity: Severity;
  variant?: StatusBadgeProps['variant'];
  className?: string;
}

/** Severidade com ícone de forma diferente por nível, além da cor e do texto. */
export function SeverityBadge({ severity, variant, className }: SeverityBadgeProps) {
  const meta = SEVERITY_META[severity];
  return (
    <StatusBadge tone={meta.tone} icon={SEVERITY_ICON[severity]} variant={variant} className={className}>
      {meta.label}
    </StatusBadge>
  );
}
