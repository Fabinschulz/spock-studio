import type { ReactNode } from 'react';

import styles from './WorkspaceList.module.scss';

export interface WorkspaceListItem {
  id: string;
  label: string;
  /** Uma linha de estado, só quando ela é real (contagem lida, situação conhecida). */
  detail?: ReactNode;
}

export interface WorkspaceListGroup {
  id: string;
  label: string;
  items: readonly WorkspaceListItem[];
}

/** O nome do item escolhido, para o cabeçalho dizer em que área da tela a pessoa está. */
export function labelOfItem(groups: readonly WorkspaceListGroup[], id: string): string | undefined {
  return groups.flatMap((group) => group.items).find((item) => item.id === id)?.label;
}

export interface WorkspaceListProps {
  /** O nome da navegação: o leitor de tela anuncia "Áreas, navegação". */
  label: string;
  groups: readonly WorkspaceListGroup[];
  value: string;
  onChange: (id: string) => void;
}

/**
 * A lista lateral de uma `Workspace` que divide a tela em áreas: grupos com título e itens de uma ação só. O item atual
 * leva `aria-current`; trocar de item é só trocar o conteúdo central, nunca navegar.
 */
export function WorkspaceList({ label, groups, value, onChange }: WorkspaceListProps) {
  return (
    <nav aria-label={label} className={styles.list}>
      {groups.map((group) => (
        <section key={group.id} className={styles.group} aria-label={group.label}>
          <h2 className={styles.heading}>{group.label}</h2>
          <ul className={styles.items}>
            {group.items.map((item) => (
              <li key={item.id}>
                <button
                  type="button"
                  className={styles.item}
                  aria-current={item.id === value ? 'true' : undefined}
                  onClick={() => onChange(item.id)}
                >
                  <span className={styles.label}>{item.label}</span>
                  {item.detail ? <span className={styles.detail}>{item.detail}</span> : null}
                </button>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </nav>
  );
}
