import { Disclosure } from '@/shared/components';
import { ActorMark, StatusChip } from '@/shared/components/ui';
import type { Tone } from '@mariliz/ui-kit';

import {
  MAX_SCORE,
  PASSING_SCORE,
  deriveVerifications,
  type CriterionScore,
  type Evaluation,
  type Verification,
  type VerificationStatus
} from '../../domain/verifications';
import styles from './verification-section.module.scss';

const STATUS: Record<VerificationStatus, { label: string; tone: Tone }> = {
  passed: { label: 'Passou', tone: 'success' },
  'below-minimum': { label: 'Abaixo do mínimo', tone: 'warning' },
  'not-run': { label: 'Não executada', tone: 'neutral' }
};

const STATE_SENTENCE: Record<Exclude<VerificationStatus, 'not-run'>, string> = {
  passed: 'Todos os critérios alcançaram a nota mínima.',
  'below-minimum': 'Algum critério ficou abaixo da nota mínima.'
};

const percent = (score: number) => `${Math.min(100, Math.max(0, (score / MAX_SCORE) * 100))}%`;

function ScoreMeter({ item }: { item: CriterionScore }) {
  return (
    <li className={styles.criterion}>
      <span className={styles.criterionName}>{item.label}</span>
      <div
        role="meter"
        aria-label={item.label}
        aria-valuemin={0}
        aria-valuemax={MAX_SCORE}
        aria-valuenow={item.score}
        aria-valuetext={`${item.score} de ${MAX_SCORE}`}
        className={styles.meter}
      >
        <span className={item.passing ? styles.fill : styles.fillLow} style={{ width: percent(item.score) }} />
        <span className={styles.minimum} style={{ left: percent(PASSING_SCORE) }} aria-hidden="true" />
      </div>
      <span className={styles.criterionScore}>
        {item.score} de {MAX_SCORE}
        {item.passing ? '' : ' (abaixo do mínimo)'}
      </span>
    </li>
  );
}

function VerificationRow({ item }: { item: Verification }) {
  const status = STATUS[item.status];
  const ran = item.status !== 'not-run';

  return (
    <li className={styles.row} data-testid={`verification-${item.id}`}>
      <div className={styles.head}>
        <ActorMark actor="check" />
        <span className={styles.name}>{item.label}</span>
        <StatusChip tone={status.tone}>{status.label}</StatusChip>
      </div>
      <p className={styles.state}>{ran ? STATE_SENTENCE[item.status as 'passed' | 'below-minimum'] : item.reason}</p>
      {ran ? (
        <>
          <p className={styles.note}>
            Uma opinião registrada por um avaliador independente. Ela não decide o resultado da execução.
          </p>
          <ul className={styles.criteria} aria-label={`Notas de ${item.label}`}>
            {item.scores.map((score) => (
              <ScoreMeter key={score.criterion} item={score} />
            ))}
          </ul>
          <Disclosure summary="Ver a justificativa">
            <p className={styles.rationale}>{item.rationale}</p>
          </Disclosure>
          <p className={styles.note}>
            Modelo: {item.model} ({item.modelVersion}), critérios versão {item.criteriaVersion}.
          </p>
        </>
      ) : null}
    </li>
  );
}

/**
 * O conteúdo de "Como isto foi verificado". O contrato traz `verdict: 'deterministic'`, que diz como o resultado é decidido (regras
 * que se conferem), não uma aprovação: por isso a tela explica quem decide e mostra cada verificação com o próprio estado.
 */
export function VerificationSection({
  evaluation,
  limitations
}: {
  evaluation: Evaluation | undefined;
  limitations: readonly { code: string; message: string }[];
}) {
  if (!evaluation) return <p>Esta execução não registrou verificações.</p>;

  const verifications = deriveVerifications(evaluation, limitations);

  return (
    <div className={styles.root}>
      <p className={styles.rule}>
        Quem decide: regras que o Spock confere (veredito determinístico). A opinião do modelo fica registrada e não
        decide o resultado.
      </p>
      {evaluation.tokens > 0 ? <p className={styles.tokens}>Tokens da avaliação: {evaluation.tokens}</p> : null}
      <ul className={styles.list} aria-label="Verificações desta execução">
        {verifications.map((item) => (
          <VerificationRow key={item.id} item={item} />
        ))}
      </ul>
    </div>
  );
}
