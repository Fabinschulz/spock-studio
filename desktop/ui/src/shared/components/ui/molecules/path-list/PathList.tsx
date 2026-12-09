import { useCopyToClipboard } from '@/shared/hooks';
import { cn } from '@/shared/utils';
import { Button, CopyIcon, DoneIcon } from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

import styles from './PathList.module.scss';

export interface PathListItem {
  path: string;
  /** Contexto curto à direita do caminho ("indexado", "12 mil caracteres"). */
  note?: ReactNode;
  /** O que há naquele arquivo (os imports, a referência): abaixo do caminho, quebrando em quantas linhas precisar. */
  detail?: ReactNode;
  tone?: 'neutral' | 'warning';
}

export interface PathListProps {
  'aria-label': string;
  items: readonly PathListItem[];
  /** Quantos aparecem antes de "Mostrar todos": listas de projeto passam de centenas. */
  initialCount?: number;
  /** Quando a lista que chegou já é um recorte do total, o texto de quem corta diz isso. */
  total?: number;
}

/**
 * Caminhos e nomes técnicos: fonte monoespaçada, quebra controlada (nunca estoura a largura), recolhidos por padrão e com
 * cópia por linha e da lista toda.
 */
export function PathList({ 'aria-label': label, items, initialCount = 8, total }: PathListProps) {
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 2500 });
  const [copied, setCopied] = useState<string | null>(null);
  const [expanded, setExpanded] = useState(false);
  const visible = expanded ? items : items.slice(0, initialCount);
  const hidden = items.length - visible.length;

  const copyText = (text: string) => {
    setCopied(text);
    void copy(text);
  };

  return (
    <div className={styles.root}>
      <ul className={styles.list} aria-label={label}>
        {visible.map((item) => (
          <li key={item.path} className={cn(styles.row, item.detail !== undefined && styles.withDetail)}>
            {item.detail === undefined ? (
              <code className={styles.path}>{item.path}</code>
            ) : (
              <div className={styles.entry}>
                <code className={styles.path}>{item.path}</code>
                <div className={styles.detail}>{item.detail}</div>
              </div>
            )}
            {item.note ? (
              <span className={cn(styles.note, item.tone === 'warning' && styles.warning)}>{item.note}</span>
            ) : null}
            <Button
              type="button"
              variant="text"
              color="inherit"
              size="small"
              className={styles.copy}
              aria-label={`Copiar ${item.path}`}
              onClick={() => copyText(item.path)}
            >
              {state === 'copied' && copied === item.path ? (
                <DoneIcon sx={{ fontSize: 16 }} aria-hidden="true" />
              ) : (
                <CopyIcon sx={{ fontSize: 16 }} aria-hidden="true" />
              )}
            </Button>
          </li>
        ))}
      </ul>
      <div className={styles.footer}>
        {hidden > 0 ? (
          <Button type="button" variant="text" size="small" onClick={() => setExpanded(true)}>
            Mostrar todos ({items.length})
          </Button>
        ) : expanded && items.length > initialCount ? (
          <Button type="button" variant="text" size="small" onClick={() => setExpanded(false)}>
            Mostrar menos
          </Button>
        ) : null}
        {total !== undefined && total > items.length ? (
          <span className={styles.note}>
            {items.length} de {total.toLocaleString('pt-BR')}
          </span>
        ) : null}
        <Button
          type="button"
          variant="text"
          color="inherit"
          size="small"
          onClick={() => copyText(items.map((item) => item.path).join('\n'))}
        >
          Copiar lista
        </Button>
      </div>
      <span role="status" className="visually-hidden">
        {state === 'copied' ? 'Copiado' : state === 'failed' ? 'Não foi possível copiar' : ''}
      </span>
    </div>
  );
}
