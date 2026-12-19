import { useId, type ReactNode } from 'react';

import styles from './request-section.module.scss';

interface RequestSectionProps {
  icon: ReactNode;
  title: string;
  tag?: 'required' | 'optional';
  hint?: ReactNode;
  children: ReactNode;
}

/** Um bloco do pedido: ícone, título, se é obrigatório ou opcional (em texto, nunca só em cor) e o que ele decide. */
export function RequestSection({ icon, title, tag, hint, children }: RequestSectionProps) {
  const titleId = useId();
  return (
    <section className={styles.section} aria-labelledby={titleId}>
      <div className={styles.head}>
        <span className={styles.icon} aria-hidden="true">
          {icon}
        </span>
        <h2 id={titleId} className={styles.title}>
          {title}
        </h2>
        {tag ? (
          <span className={tag === 'required' ? styles.required : styles.optional}>
            {tag === 'required' ? 'Obrigatório' : 'Opcional'}
          </span>
        ) : null}
      </div>
      {hint ? <p className={styles.hint}>{hint}</p> : null}
      {children}
    </section>
  );
}
