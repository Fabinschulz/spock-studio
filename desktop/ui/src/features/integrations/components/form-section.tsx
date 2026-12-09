import { CheckCircleIcon } from '@mariliz/ui-kit';
import { useId, type ReactNode, type ElementType } from 'react';

import styles from './form-section.module.scss';

interface FormSectionProps {
  /** A ordem em que a pessoa preenche: o número guia sem obrigar uma página por etapa. */
  step: number;
  /** O ícone do trecho enquanto ele não está pronto; pronto, vira um visto. */
  icon?: ElementType;
  done?: boolean;
  title: string;
  description?: string;
  children: ReactNode;
}

/** Um trecho do formulário com título, número e uma frase do que ele pede. O nome acessível do grupo é o título. */
export function FormSection({ step, icon: Icon, done = false, title, description, children }: FormSectionProps) {
  const titleId = useId();
  return (
    <section className={styles.section} aria-labelledby={titleId}>
      <div className={styles.head}>
        <span className={`${styles.step} ${done ? styles.done : ''}`} aria-hidden="true">
          {done ? <CheckCircleIcon sx={{ fontSize: 16 }} /> : Icon ? <Icon sx={{ fontSize: 14 }} /> : step}
        </span>
        <div className={styles.titles}>
          <h3 id={titleId} className={styles.title}>
            {title}
          </h3>
          {description ? <p className={styles.description}>{description}</p> : null}
        </div>
      </div>
      <div className={styles.fields}>{children}</div>
    </section>
  );
}
