import { AppIcon } from '../../atoms/app-icon';
import { useCopyToClipboard } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { Fragment, useEffect, useId, useRef, type ReactNode } from 'react';

import styles from './AgentPrompt.module.scss';

export interface AgentPromptProps {
  /** O texto exato que vai para o agente; é o mesmo que se copia. */
  prompt: string;
  /** Nome do bloco, que também nomeia a região para o leitor de tela. */
  label?: string;
}

const TOOL = /\b(?:spock|iac)_[a-z0-9_]+\b/g;

/** As ferramentas do MCP do Spock citadas no pedido ganham destaque: é o que a pessoa procura no agente. */
function highlight(prompt: string): ReactNode[] {
  const parts: ReactNode[] = [];
  let last = 0;
  for (const match of prompt.matchAll(TOOL)) {
    const start = match.index;
    if (start > last) parts.push(<Fragment key={`t${last}`}>{prompt.slice(last, start)}</Fragment>);
    parts.push(
      <code key={`c${start}`} className={styles.tool}>
        {match[0]}
      </code>
    );
    last = start + match[0].length;
  }
  if (last < prompt.length) parts.push(<Fragment key={`t${last}`}>{prompt.slice(last)}</Fragment>);
  return parts;
}

/**
 * O pedido pronto para colar no agente: texto monoespaçado, só leitura, com a cópia como ação principal e a confirmação
 * à vista. Se a área de transferência recusar, o texto fica selecionado para a pessoa copiar pelo teclado.
 */
export function AgentPrompt({ prompt, label = 'Pedido para o agente' }: AgentPromptProps) {
  const labelId = useId();
  const text = useRef<HTMLPreElement>(null);
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 4000 });

  useEffect(() => {
    if (state === 'failed' && text.current) window.getSelection()?.selectAllChildren(text.current);
  }, [state]);

  return (
    <figure className={styles.root} aria-labelledby={labelId}>
      <div className={styles.bar}>
        <span id={labelId} className={styles.label}>
          <AppIcon name="terminal" size="sm" />
          {label}
        </span>
        <Button
          type="button"
          variant="contained"
          size="small"
          className={styles.copy}
          startIcon={
            state === 'copied' ? <AppIcon name="check" size="inherit" /> : <AppIcon name="copy" size="inherit" />
          }
          onClick={() => void copy(prompt)}
        >
          {state === 'copied' ? 'Copiado' : 'Copiar pedido'}
        </Button>
      </div>
      <pre ref={text} className={styles.text}>
        {highlight(prompt)}
      </pre>
      <p role="status" className={state === 'idle' ? 'visually-hidden' : styles[state]}>
        {state === 'copied'
          ? 'Pedido copiado. Cole no seu agente.'
          : state === 'failed'
            ? 'Não foi possível copiar sozinho. O texto já está selecionado: copie com Ctrl+C.'
            : ''}
      </p>
    </figure>
  );
}
