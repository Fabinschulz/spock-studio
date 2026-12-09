import { cn } from '@/shared/utils';
import { useRef, type KeyboardEvent, type ReactNode } from 'react';

import styles from './TabStrip.module.scss';

export interface TabStripItem<Id extends string> {
  id: Id;
  label: string;
  /** Ícone antes do nome; é decorativo, o nome da aba continua sendo o texto. */
  icon?: ReactNode;
  /** Contagem ou estado curto depois do nome ("12"). */
  badge?: ReactNode;
}

export interface TabStripProps<Id extends string> {
  /** Prefixo dos ids das abas e dos painéis: quem renderiza o painel usa `tabId` e `tabPanelId` com o mesmo valor. */
  id: string;
  'aria-label': string;
  tabs: readonly TabStripItem<Id>[];
  value: Id;
  onChange: (id: Id) => void;
  /** Controles da própria faixa, à direita das abas (ações da aba aberta). */
  trailing?: ReactNode;
  className?: string;
}

/** O id do painel de uma aba, para quem renderiza o painel apontar de volta: `role="tabpanel"` e `aria-labelledby`. */
export const tabPanelId = (stripId: string, tab: string) => `${stripId}-painel-${tab}`;
export const tabId = (stripId: string, tab: string) => `${stripId}-aba-${tab}`;

/**
 * Abas controladas, no padrão do ARIA: setas trocam a aba, Home e End vão às pontas e só a aba atual entra na ordem do Tab.
 * Existe porque a tela precisa trocar de aba por ação própria (abrir uma tabela leva à consulta), e o `TabBar` da biblioteca
 * guarda a aba por dentro.
 */
export function TabStrip<Id extends string>({
  id: stripId,
  'aria-label': label,
  tabs,
  value,
  onChange,
  trailing,
  className
}: TabStripProps<Id>) {
  const list = useRef<HTMLDivElement>(null);

  const move = (event: KeyboardEvent, index: number) => {
    const last = tabs.length - 1;
    const target = {
      ArrowRight: index === last ? 0 : index + 1,
      ArrowLeft: index === 0 ? last : index - 1,
      Home: 0,
      End: last
    }[event.key];
    if (target === undefined) return;
    event.preventDefault();
    const next = tabs[target];
    if (!next) return;
    onChange(next.id);
    list.current?.querySelector<HTMLElement>(`[data-tab="${next.id}"]`)?.focus();
  };

  return (
    <div className={cn(styles.strip, className)}>
      <div ref={list} role="tablist" aria-label={label} className={styles.list}>
        {tabs.map((tab, index) => {
          const selected = tab.id === value;
          return (
            <button
              key={tab.id}
              type="button"
              role="tab"
              id={tabId(stripId, tab.id)}
              data-tab={tab.id}
              aria-selected={selected}
              aria-controls={tabPanelId(stripId, tab.id)}
              tabIndex={selected ? 0 : -1}
              className={styles.tab}
              onClick={() => onChange(tab.id)}
              onKeyDown={(event) => move(event, index)}
            >
              {tab.icon ? (
                <span className={styles.icon} aria-hidden="true">
                  {tab.icon}
                </span>
              ) : null}
              {tab.label}
              {tab.badge === undefined ? null : <span className={styles.badge}>{tab.badge}</span>}
            </button>
          );
        })}
      </div>
      {trailing ? <div className={styles.trailing}>{trailing}</div> : null}
    </div>
  );
}
