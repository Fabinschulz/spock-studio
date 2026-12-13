import { cn } from '@/shared/utils';
import { Button, CountBadge, Tooltip } from '@mariliz/ui-kit';
import { useId } from 'react';
import { Link, NavLink, useLocation } from 'react-router';
import styles from './AppShell.module.scss';
import type { NavItem } from './navigation';

export function NavEntry({ item, className }: { item: NavItem; className?: string }) {
  const reasonId = useId();
  const summaryId = useId();
  const { pathname } = useLocation();

  if (item.to && !item.unavailableReason) {
    // O resumo fica fora do nome do link (o nome continua sendo só o do item) e chega ao leitor de tela como descrição.
    const describedBy = item.summary ? summaryId : undefined;
    const content = (
      <>
        <span className={styles.itemIcon} data-icon-tone={item.iconTone} aria-hidden="true">
          {item.icon}
        </span>
        <span className={styles.itemBody}>
          <span className={styles.itemText}>
            <span className={styles.itemLabel}>{item.label}</span>
            {item.activity ? (
              <CountBadge count={item.activity.text} label={item.activity.label} tone={item.activity.tone} />
            ) : null}
          </span>
          {item.summary ? (
            <span id={summaryId} className={styles.itemSummary} aria-hidden="true">
              {item.summary}
            </span>
          ) : null}
        </span>
      </>
    );
    // Um item com abas fica marcado em qualquer uma delas; o NavLink só reconheceria a própria rota.
    const link = item.tabs ? (
      <Link
        to={item.to}
        className={cn(styles.item, className)}
        aria-current={item.tabs.some((tab) => tab.to === pathname) ? 'page' : undefined}
        aria-describedby={describedBy}
      >
        {content}
      </Link>
    ) : (
      <NavLink to={item.to} end={item.end} className={cn(styles.item, className)} aria-describedby={describedBy}>
        {content}
      </NavLink>
    );
    // O menu mostra só o nome: o que se faz na tela aparece como dica, sem poluir a lista.
    return item.summary ? (
      <Tooltip title={item.summary} placement="right">
        {link}
      </Tooltip>
    ) : (
      link
    );
  }

  return (
    <Button
      variant="text"
      color="inherit"
      className={cn(styles.item, styles.unavailable, className)}
      aria-disabled="true"
      aria-describedby={reasonId}
    >
      <span className={styles.itemIcon} data-icon-tone={item.iconTone} aria-hidden="true">
        {item.icon}
      </span>
      <span className={styles.itemText}>
        <span className={styles.itemLabel}>{item.label}</span>
        <span id={reasonId} className={styles.itemReason}>
          {item.unavailableReason}
        </span>
      </span>
    </Button>
  );
}
