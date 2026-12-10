import { cn } from '@/shared/utils';
import { useId, type ReactNode } from 'react';

import styles from './RecentListItem.module.scss';

export interface RecentListItemProps {
  /** O ícone do tipo do item (pasta, execução, tarefa). Decorativo: o título diz o mesmo. */
  icon: ReactNode;
  title: ReactNode;
  /** Uma linha curta de apoio: data, caminho, projeto. O detalhe longo não cabe aqui. */
  meta?: ReactNode;
  /** O estado do item, quando há um. Sempre com texto: a cor sozinha não diz nada. */
  status?: ReactNode;
  /** A ação principal da linha. Sem ela a linha só informa. */
  onOpen?: () => void;
  /** Nome acessível da ação principal quando o texto da linha não basta. */
  openLabel?: string;
  /** O que a ação abre, para o leitor de tela (um diálogo, por exemplo). */
  haspopup?: 'dialog';
  /** O item é o que está aberto agora. */
  current?: boolean;
  /** A ação principal existe mas não pode ser usada agora; o motivo vai em `meta`. */
  disabled?: boolean;
  /** Ações à direita, fora da área clicável da linha (a lixeira, por exemplo). */
  actions?: ReactNode;
  /** O detalhe que a linha mostra sob demanda, abaixo dela. */
  children?: ReactNode;
  className?: string;
}

/**
 * Uma linha de lista recente: ícone, título, apoio e estado à esquerda, e as ações do item à direita. A área do texto é
 * um botão só; as ações ficam ao lado dela, nunca dentro, para um clique na lixeira não abrir o item.
 */
export function RecentListItem({
  icon,
  title,
  meta,
  status,
  onOpen,
  openLabel,
  haspopup,
  current,
  disabled,
  actions,
  children,
  className
}: RecentListItemProps) {
  const metaId = useId();
  // Com `openLabel` o nome do botão troca o texto da linha: o apoio (tipo, prioridade, data) segue como descrição.
  const describedBy = onOpen && openLabel && meta ? metaId : undefined;
  const content = (
    <>
      <span className={styles.icon} aria-hidden="true">
        {icon}
      </span>
      <span className={styles.text}>
        <span className={styles.title}>{title}</span>
        {meta ? (
          <span id={metaId} className={styles.meta}>
            {meta}
          </span>
        ) : null}
      </span>
      {status ? <span className={styles.status}>{status}</span> : null}
    </>
  );

  return (
    <li className={cn(styles.item, current && styles.current, className)}>
      <div className={styles.row}>
        {onOpen ? (
          <button
            type="button"
            className={styles.main}
            aria-label={openLabel}
            aria-describedby={describedBy}
            aria-haspopup={haspopup}
            aria-current={current ? 'true' : undefined}
            aria-disabled={disabled || undefined}
            onClick={disabled ? undefined : onOpen}
          >
            {content}
          </button>
        ) : (
          <div className={styles.main}>{content}</div>
        )}
        {actions ? <span className={styles.actions}>{actions}</span> : null}
      </div>
      {children}
    </li>
  );
}
