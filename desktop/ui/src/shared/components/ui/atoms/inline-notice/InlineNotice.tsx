import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';

import { InfoGlyph } from '../icons';
import styles from './InlineNotice.module.scss';

export type NoticeTone = 'info' | 'warning' | 'danger' | 'success';

interface InlineNoticeProps {
  tone?: NoticeTone;
  title?: string;
  children: ReactNode;
  className?: string;
}

/**
 * Callout com borda fina + fundo do tom, sem o bloco preenchido do Alert do MUI.
 * Só `danger` interrompe o leitor (`role="alert"`); info/aviso/sucesso usam `note`/`status`.
 */
export function InlineNotice({ tone = 'info', title, children, className }: InlineNoticeProps) {
  const role = tone === 'danger' ? 'alert' : tone === 'success' ? 'status' : 'note';

  return (
    <div className={cn(styles.notice, styles[tone], className)} role={role}>
      <span className={styles.icon} aria-hidden="true">
        <InfoGlyph size={16} />
      </span>
      <div className={styles.body}>
        {title ? <p className={styles.title}>{title}</p> : null}
        <div className={styles.text}>{children}</div>
      </div>
    </div>
  );
}
