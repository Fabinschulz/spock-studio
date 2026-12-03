import { SurfaceCard } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';
import { Link } from 'react-router';

import styles from './next-step-card.module.scss';
import { SETUP_STEPS, type SetupStep } from './steps';

interface NextStepCardProps {
  step: SetupStep;
  /** Escolhe a pasta do projeto; a tela de configuração abre em seguida. */
  onPickProject: () => void;
  /** Esconde o guia de primeiros passos (cartão e lista). */
  onDismiss: () => void;
  /** Abre a lista completa; o cartão já aponta o próximo. */
  onShowAll?: () => void;
}

/** Uma coisa só a fazer, com um clique: a lista completa só aparece se a pessoa pedir. */
export function NextStepCard({ step, onPickProject, onDismiss, onShowAll }: NextStepCardProps) {
  const titleId = useId();
  const position = SETUP_STEPS.findIndex((entry) => entry.id === step.id) + 1;

  return (
    <SurfaceCard as="section" className={styles.card} aria-labelledby={titleId}>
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
      <div className={styles.footer}>
        {step.id === 'project' ? (
          <button type="button" className={styles.action} onClick={onPickProject}>
            {step.action}
          </button>
        ) : (
          <Link to={step.to} className={styles.action}>
            {step.action}
          </Link>
        )}
        <div className={styles.meta}>
          {onShowAll ? (
            <Button variant="text" color="inherit" size="small" onClick={onShowAll}>
              Ver todos os primeiros passos
            </Button>
          ) : null}
          <Button variant="text" color="inherit" size="small" onClick={onDismiss}>
            Ocultar
          </Button>
        </div>
      </div>
    </SurfaceCard>
  );
}
