import { useId } from 'react';
import { Link } from 'react-router';

import styles from './next-step-card.module.scss';
import { SETUP_STEPS, type SetupStep } from './steps';

interface NextStepCardProps {
  step: SetupStep;
  /** Escolhe a pasta do projeto; a tela de configuração abre em seguida. */
  onPickProject: () => void;
}

/** Uma coisa só a fazer, com um clique: o resto da lista de primeiros passos fica logo abaixo, para quem quiser ver tudo. */
export function NextStepCard({ step, onPickProject }: NextStepCardProps) {
  const titleId = useId();
  const position = SETUP_STEPS.findIndex((entry) => entry.id === step.id) + 1;

  return (
    <section className={styles.card} aria-labelledby={titleId}>
      <div className={styles.text}>
        <p className={styles.eyebrow}>
          Seu próximo passo · {position} de {SETUP_STEPS.length}
          {step.optional ? ' · opcional' : ''}
        </p>
        <h2 id={titleId} className={styles.title}>
          {step.title}
        </h2>
        <p className={styles.description}>{step.description}</p>
      </div>
      {step.id === 'project' ? (
        <button type="button" className={styles.action} onClick={onPickProject}>
          {step.action}
        </button>
      ) : (
        <Link to={step.to} className={styles.action}>
          {step.action}
        </Link>
      )}
    </section>
  );
}
