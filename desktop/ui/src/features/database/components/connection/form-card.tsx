import { useId, type ReactNode } from 'react';

import styles from './connection-drawer.module.scss';

interface FormCardProps {
  title: string;
  /** Um ícone do kit ao lado do título: ajuda a achar o grupo de relance. É decoração, o título já diz o que é. */
  icon?: ReactNode;
  /** Uma linha que diz para que serve o grupo e o que vale em branco: fica fora dos campos para as linhas alinharem. */
  hint?: ReactNode;
  children: ReactNode;
}

/**
 * Um grupo de campos do formulário: borda, título e uma grade de 12 colunas onde cada campo escolhe quantas ocupa. É um
 * grupo nomeado pelo título (o que um `fieldset` diria), sem a legenda presa à borda, que não se deixa estilizar.
 */
export function FormCard({ title, icon, hint, children }: FormCardProps) {
  const titleId = useId();
  return (
    <section role="group" aria-labelledby={titleId} className={styles.card}>
      <h3 id={titleId} className={styles.legend}>
        {icon ? (
          <span className={styles.icon} aria-hidden="true">
            {icon}
          </span>
        ) : null}
        {title}
      </h3>
      {hint ? <p className={styles.hint}>{hint}</p> : null}
      <div className={styles.row}>{children}</div>
    </section>
  );
}
