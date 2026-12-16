import { useId, type ReactNode } from 'react';

import { AppIcon, type AppIconName } from '../../atoms/app-icon';
import styles from './FormSection.module.scss';

interface FormSectionProps {
  /** A ordem em que a pessoa preenche: o número guia sem obrigar uma página por etapa. */
  step: number;
  /** O ícone do trecho enquanto ele não está pronto; pronto, vira um visto. */
  icon?: AppIconName;
  done?: boolean;
  title: string;
  /** Logo abaixo do título da página vale `2`; dentro de outra seção, `3` (padrão): a ordem dos títulos não pode pular. */
  level?: 2 | 3;
  description?: string;
  children: ReactNode;
}

/** Um trecho do formulário com título, número e uma frase do que ele pede. O nome acessível do grupo é o título. */
export function FormSection({ step, icon, done = false, title, level = 3, description, children }: FormSectionProps) {
  const titleId = useId();
  const Heading = level === 2 ? 'h2' : 'h3';
  return (
    <section className={styles.section} aria-labelledby={titleId}>
      <div className={styles.head}>
        <span className={`${styles.step} ${done ? styles.done : ''}`} aria-hidden="true">
          {done ? <AppIcon name="success" size="sm" /> : icon ? <AppIcon name={icon} size="xs" /> : step}
        </span>
        <div className={styles.titles}>
          <Heading id={titleId} className={styles.title}>
            {title}
          </Heading>
          {description ? <p className={styles.description}>{description}</p> : null}
        </div>
      </div>
      <div className={styles.fields}>{children}</div>
    </section>
  );
}
