import { InlineNotice, StatusLabel } from '@/shared/components';
import type { PlanContent } from '@/shared/schema';

import { RISK_LEVEL_LABEL, RISK_LEVEL_TONE } from '../domain/plan-labels';
import { EvidenceList } from './evidence-list';
import styles from './plan-panel.module.scss';

const titleOf = (content: PlanContent, key: string) => content.items.find((item) => item.key === key)?.title ?? '';
const withTitle = (content: PlanContent, key: string) => {
  const title = titleOf(content, key);
  return title ? `${key} (${title})` : key;
};

/** As fases, o cronograma de paralelismo, os riscos do conjunto e o que o plano não sabe. Só descreve: nada aqui inicia execução. */
export function PlanOverview({ content }: { content: PlanContent }) {
  const { schedule, phases } = content;
  return (
    <>
      {content.cycles.length > 0 ? (
        <InlineNotice tone="danger">
          <p>Dependência circular: o plano não pode ser aprovado enquanto ela existir.</p>
          <ul className={styles.plainList}>
            {content.cycles.map((cycle) => (
              <li key={cycle.keys.join('>')}>
                {cycle.keys.join(' → ')}
                <EvidenceList evidence={cycle.evidence} label={`Evidências do ciclo ${cycle.keys.join(', ')}`} />
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}

      {phases.length > 0 ? (
        <section className={styles.block} aria-label="Fases">
          <h4 className={styles.blockTitle}>Fases</h4>
          <ol className={styles.plainList}>
            {phases.map((phase) => (
              <li key={phase.index}>
                <p className={styles.phaseTitle}>
                  {phase.index}. {phase.title}
                </p>
                <p className={styles.muted}>{phase.reason}</p>
                <p>{phase.items.join(', ')}</p>
              </li>
            ))}
          </ol>
        </section>
      ) : null}

      <section className={styles.block} aria-label="Paralelismo">
        <h4 className={styles.blockTitle}>Paralelismo</h4>
        <p>
          Até {schedule.maxParallel} {schedule.maxParallel === 1 ? 'tarefa por vez' : 'tarefas ao mesmo tempo'}.{' '}
          {schedule.isolation.available
            ? 'Cada uma pode ter a própria cópia do projeto: '
            : 'Sem cópia isolada por tarefa: '}
          {schedule.isolation.reason}
        </p>
        {schedule.steps.length > 0 ? (
          <ol className={styles.plainList}>
            {schedule.steps.map((step) => (
              <li key={step.index}>
                <p>
                  <StatusLabel tone={step.mode === 'parallel' ? 'success' : 'neutral'}>
                    {step.mode === 'parallel' ? 'Em paralelo' : 'Em sequência'}
                  </StatusLabel>{' '}
                  {step.items.join(', ')}
                </p>
                <p className={styles.muted}>{step.reason}</p>
                {step.checks.length > 0 ? (
                  <ul className={styles.plainList} aria-label={`Verificações da etapa ${step.index}`}>
                    {step.checks.map((check) => (
                      <li key={check}>{check}</li>
                    ))}
                  </ul>
                ) : null}
              </li>
            ))}
          </ol>
        ) : null}
      </section>

      {content.risks.length > 0 ? (
        <section className={styles.block} aria-label="Riscos do conjunto">
          <h4 className={styles.blockTitle}>Riscos do conjunto</h4>
          <ul className={styles.plainList}>
            {content.risks.map((risk, index) => (
              <li key={`${risk.kind}-${index}`}>
                <StatusLabel tone={RISK_LEVEL_TONE[risk.level]}>
                  Risco {RISK_LEVEL_LABEL[risk.level].toLowerCase()}
                </StatusLabel>{' '}
                {risk.detail}
                <EvidenceList evidence={risk.evidence} label="Evidências do risco" />
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      <section className={styles.block} aria-label="Estimativa">
        <h4 className={styles.blockTitle}>Estimativa</h4>
        {content.estimate.status === 'estimated' ? (
          <p>
            {content.estimate.hours} h
            {content.estimate.low !== null && content.estimate.high !== null
              ? ` (entre ${content.estimate.low} e ${content.estimate.high} h)`
              : ''}
            {content.estimate.method ? `, ${content.estimate.method}` : ''}
          </p>
        ) : (
          <p>Sem estimativa{content.estimate.reason ? `: ${content.estimate.reason}` : ''}</p>
        )}
      </section>

      {content.done.length > 0 ? (
        <p className={styles.muted}>
          Já concluídas no tracker, fora do plano: {content.done.map((key) => withTitle(content, key)).join(', ')}.
        </p>
      ) : null}

      {content.limitations.length + content.code.limitations.length > 0 ? (
        <section className={styles.block} aria-label="O que o plano não sabe">
          <h4 className={styles.blockTitle}>O que o plano não sabe</h4>
          <ul className={styles.plainList}>
            {[...content.limitations, ...content.code.limitations].map((limitation) => (
              <li key={limitation}>{limitation}</li>
            ))}
          </ul>
        </section>
      ) : null}
    </>
  );
}
