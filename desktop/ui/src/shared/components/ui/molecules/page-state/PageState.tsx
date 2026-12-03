import { Button, LoadingBar } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import styles from './PageState.module.scss';

/**
 * Região de estado: o leitor de tela anuncia sem tirar o foco de onde a pessoa está. A barra é só para quem vê: o texto
 * diz o que está acontecendo, e a barra mostra que ainda está.
 */
export function LoadingState({ children }: { children: ReactNode }) {
  return (
    <div role="status" className={styles.loading}>
      <p className={styles.loadingText}>{children}</p>
      <LoadingBar className={styles.loadingBar} aria-hidden="true" />
    </div>
  );
}

/** Só se escreve quando o motor confirmou o efeito: sucesso nunca é presumido a partir de a chamada não ter falhado. */
export function SuccessState({ children }: { children: ReactNode }) {
  return (
    <p role="status" className={styles.success}>
      {children}
    </p>
  );
}

interface ErrorStateProps {
  children: ReactNode;
  onRetry?: () => void;
}

export function ErrorState({ children, onRetry }: ErrorStateProps) {
  return (
    <div role="alert" className={styles.error}>
      <p className={styles.errorText}>{children}</p>
      {onRetry ? (
        <Button type="button" variant="text" size="small" onClick={onRetry}>
          Tentar de novo
        </Button>
      ) : null}
    </div>
  );
}

interface EmptyStateProps {
  children: ReactNode;
  /** Título curto do vazio: o que falta, em uma linha. Sem título, `children` continua sendo o único texto. */
  title?: string;
  /** Um próximo passo só: o componente separa a ação do texto. */
  action?: ReactNode;
}

/**
 * Não é erro e não é "carregando": dizer qual dos três é o que evita a pessoa esperar por algo que não vem. Título e
 * ação são opcionais; a ação é o próximo passo, separada do texto.
 */
export function EmptyState({ children, title, action }: EmptyStateProps) {
  // Título tipográfico, não heading: empty states ficam entre h1 e h2 e não devem furar a ordem.
  const body = title ? (
    <>
      <p className={styles.emptyTitle}>{title}</p>
      <p className={styles.empty}>{children}</p>
    </>
  ) : (
    <p className={styles.empty}>{children}</p>
  );

  if (!action) return title ? <div className={styles.emptyBlock}>{body}</div> : body;

  return (
    <div className={styles.emptyWithAction}>
      {title ? <div className={styles.emptyBlock}>{body}</div> : body}
      {action}
    </div>
  );
}
