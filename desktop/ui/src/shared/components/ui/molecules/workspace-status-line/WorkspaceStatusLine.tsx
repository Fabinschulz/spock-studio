import type { ReactNode } from 'react';

import styles from './WorkspaceStatusLine.module.scss';

export interface WorkspaceStatusLineProps {
  /** Enquanto a leitura não chega, a linha não afirma nada; se falhar, também não. */
  state: 'loading' | 'ready' | 'error';
  /** O que a leitura concluída diz, numa frase curta. */
  children?: ReactNode;
  loadingText?: string;
  errorText?: string;
}

/**
 * O estado da tela numa linha, sob o título do workspace. Só a leitura concluída fala: carregando ou com falha, a linha diz
 * isso e nada mais, para nunca passar por "tudo certo" o que ainda não foi conferido.
 */
export function WorkspaceStatusLine({
  state,
  children,
  loadingText = 'Conferindo…',
  errorText = 'Não foi possível conferir agora.'
}: WorkspaceStatusLineProps) {
  const text = state === 'loading' ? loadingText : state === 'error' ? errorText : children;
  return (
    <p className={styles.line} data-state={state} aria-live="polite">
      {text}
    </p>
  );
}
