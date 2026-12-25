import { describeStep, shortHash } from '@/features/quality-assessment';
import { Disclosure, InlineNotice, StatusBadge } from '@/shared/components';
import type { ParityReviewedScenario, ParityScenarioReview, PlanStep } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { SUPPORT_ICON } from '../modernization/modernization-labels';
import shared from '../modernization/modernization.module.scss';
import { NO_DATA, screenWording, sideLabel } from '../../domain/parity';
import {
  OBSERVED_SIDES,
  capabilityCheckText,
  citedCapability,
  hasOwnPath,
  sameCommonSteps,
  scenarioPath
} from '../../domain/parity-observation';
import styles from './parity.module.scss';

/**
 * Os cenários que o agente gravou no projeto moderno, como o motor os conferiu: o par de funcionalidades de cada um, o
 * caminho de cada lado, os passos comuns e os avisos. O arquivo recusado aparece com os problemas e sem cenário nenhum.
 */
export function ParityScenarioList({ review }: { review: ParityScenarioReview }) {
  const check = capabilityCheckText(review);

  return (
    <div className={shared.stack}>
      <dl className={shared.facts}>
        <div>
          <dt>Arquivo no projeto moderno</dt>
          <dd className={shared.mono}>{review.path}</dd>
        </div>
        <div>
          <dt>Impressão dos cenários</dt>
          <dd className={shared.mono}>{review.hash ? shortHash(review.hash) : NO_DATA}</dd>
        </div>
      </dl>

      {review.valid ? null : (
        <>
          <InlineNotice tone="danger">
            {`Os cenários gravados não passam na conferência: ${plural(review.problems.length, 'problema', 'problemas')}. Nada pode ser executado. Peça ao agente para corrigir o arquivo e conferir de novo.`}
          </InlineNotice>
          <ul className={shared.plainList} aria-label="Problemas dos cenários">
            {review.problems.map((problem) => (
              <li key={`${problem.code}:${problem.where}`} className={shared.lead}>
                <code className={shared.mono}>{problem.where}</code>: {screenWording(problem.message)}
              </li>
            ))}
          </ul>
        </>
      )}

      {check ? <InlineNotice tone="warning">{check}</InlineNotice> : null}

      {review.scenarios.length > 0 ? (
        <ul className={shared.steps} aria-label="Cenários gravados">
          {review.scenarios.map((scenario) => (
            <li key={scenario.id} className={shared.step}>
              <ScenarioRow scenario={scenario} />
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

function ScenarioRow({ scenario }: { scenario: ParityReviewedScenario }) {
  const own = hasOwnPath(scenario);

  return (
    <Disclosure
      summary={
        <span className={styles.scenarioHead}>
          <span className={styles.scenarioTitle}>{scenario.title}</span>
          <span className={styles.qualifier}>
            {citedCapability(scenario.legacyCapability, scenario.legacyCapabilityId)} no legado e{' '}
            {citedCapability(scenario.modernCapability, scenario.modernCapabilityId)} no moderno
          </span>
          {scenario.notes.length > 0 ? <Flag tone="warning">Pode não contar</Flag> : null}
          {own ? <Flag tone="neutral">Caminho próprio por lado</Flag> : null}
          {scenario.writes.length > 0 ? <Flag tone="warning">Escreve na aplicação</Flag> : null}
        </span>
      }
    >
      <div className={styles.scenario}>
        {scenario.notes.map((note) => (
          <InlineNotice key={note.code} tone="warning">
            {screenWording(note.message)}
          </InlineNotice>
        ))}

        {own ? (
          <div className={styles.split}>
            {OBSERVED_SIDES.map((side) => (
              <StepGroup
                key={side}
                title={`Caminho só do ${sideLabel(side)}`}
                steps={scenarioPath(scenario, side).own}
                empty="Nenhum passo próprio: este lado começa pelos passos comuns."
              />
            ))}
          </div>
        ) : null}

        {sameCommonSteps(scenario) ? (
          <StepGroup
            title={own ? 'Passos comuns aos dois lados' : 'Passos, iguais nos dois lados'}
            steps={scenarioPath(scenario, 'legacy').common}
          />
        ) : (
          <div className={styles.split}>
            {OBSERVED_SIDES.map((side) => (
              <StepGroup
                key={side}
                title={`Passos comuns, com o endereço do ${sideLabel(side)}`}
                steps={scenarioPath(scenario, side).common}
              />
            ))}
          </div>
        )}

        {own ? (
          <p className={shared.lead}>
            O caminho de cada lado só leva até a tela. O que o cenário afirma está nos passos comuns, iguais nos dois: é
            isso que faz dos dois o mesmo cenário.
          </p>
        ) : null}

        {scenario.writes.length > 0 ? (
          <p className={shared.lead}>
            Escreve na aplicação, nos dois lados:{' '}
            {scenario.writes.map((write) => `${write.method} ${write.path}`).join(', ')}. Só roda se você confirmar.
          </p>
        ) : null}
      </div>
    </Disclosure>
  );
}

function Flag({ tone, children }: { tone: 'warning' | 'neutral'; children: string }) {
  return (
    <StatusBadge tone={tone} icon={SUPPORT_ICON[tone]} variant="label">
      {children}
    </StatusBadge>
  );
}

interface StepGroupProps {
  title: string;
  steps: PlanStep[];
  empty?: string;
}

function StepGroup({ title, steps, empty }: StepGroupProps) {
  return (
    <div className={styles.evidence}>
      <p className={styles.evidenceTitle}>{title}</p>
      {steps.length === 0 ? (
        <p className={shared.lead}>{empty}</p>
      ) : (
        <ol className={styles.stepList} aria-label={title}>
          {/* O mesmo passo pode repetir dentro de um cenário; a lista é estática, então a posição é a chave. */}
          {steps.map((step, index) => (
            <li key={`${index}:${step.kind}`}>{describeStep(step)}</li>
          ))}
        </ol>
      )}
    </div>
  );
}
