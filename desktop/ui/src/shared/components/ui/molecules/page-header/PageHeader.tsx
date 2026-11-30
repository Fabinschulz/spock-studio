import type { ReactNode } from 'react';
import { Disclosure } from '../disclosure';
import styles from './PageHeader.module.scss';
import { TrailNav } from './trail-nav';

export interface Crumb {
  label: string;
  to?: string;
}

interface PageHeaderProps {
  title: ReactNode;
  description?: ReactNode;
  details?: ReactNode;
  breadcrumb?: readonly Crumb[];
  actions?: ReactNode;
}

export function PageHeader({ title, description, details, breadcrumb, actions }: PageHeaderProps) {
  return (
    <header className={styles.header}>
      <TrailNav trail={breadcrumb ?? []} />
      <div className={styles.row}>
        <h1 className={styles.title}>{title}</h1>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
      {description ? <p className={styles.description}>{description}</p> : null}
      {details ? <Disclosure summary="Como funciona">{details}</Disclosure> : null}
    </header>
  );
}
