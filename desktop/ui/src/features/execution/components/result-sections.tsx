import { Disclosure } from '@/shared/components';
import { InlineNotice, PageSection } from '@/shared/components/ui';
import { actionStatusLabel } from '@/shared/utils';

import { AREA_LABEL } from '../domain/labels';
import { splitLimitations } from '../domain/limitations';
import { failureHint, riskLabel } from '../domain/run-workspace';
import type { WorkflowSnapshot } from '@/shared/schema';
import styles from './workspace.module.scss';

type Result = NonNullable<WorkflowSnapshot['result']>;

export function FailureNotice({ error }: { error: NonNullable<Result['error']> }) {
  const hint = failureHint(error.code);
  return (
    <InlineNotice tone="danger" title="A execução falhou">
      <p className={styles.noticeText}>{error.message}</p>
      {hint ? <p className={styles.noticeText}>{hint}</p> : null}
      <p className={styles.noticeText}>
        Código: <span className={styles.mono}>{error.code}</span>
      </p>
    </InlineNotice>
  );
}

export function Timeline({ items }: { items: readonly { seq: number; text: string }[] }) {
  return (
    <ol className={styles.list} aria-label="O que aconteceu" aria-live="polite">
      {items.map((item) => (
        <li key={item.seq} className={styles.row}>
          {item.text}
        </li>
      ))}
    </ol>
  );
}

export function ImpactSection({ impact }: { impact: NonNullable<Result['impact']> }) {
  return (
    <PageSection title="Impacto técnico">
      <ul className={styles.list}>
        {impact.areas.map((area) => (
          <li key={area}>{AREA_LABEL[area] ?? area}</li>
        ))}
      </ul>
      {impact.risks.length > 0 ? (
        <>
          <h3 className={styles.subtitle}>Riscos</h3>
          <ul className={styles.list}>
            {impact.risks.map((risk) => (
              <li key={risk}>{riskLabel(risk)}</li>
            ))}
          </ul>
        </>
      ) : null}
    </PageSection>
  );
}

export function UsageSection({ usage }: { usage: NonNullable<Result['usage']> }) {
  return (
    <p>
      {usage.modelCalls} chamada(s) · {usage.inputTokens} tokens de entrada · {usage.outputTokens} de saída. Contado
      pelo motor.
    </p>
  );
}

export function LimitationsSection({ limitations }: { limitations: Result['limitations'] }) {
  const { affecting, informative } = splitLimitations(limitations);
  return (
    <div className={styles.limitations}>
      {affecting.length > 0 ? (
        <>
          <h3 className={styles.subtitle}>Afetam o resultado ({affecting.length})</h3>
          <ul className={styles.list} aria-label="Limitações que afetam o resultado">
            {affecting.map((item) => (
              <li key={item.code}>{item.message}</li>
            ))}
          </ul>
        </>
      ) : null}
      {informative.length > 0 ? (
        <Disclosure
          summary={`Informativas (${informative.length}): dizem o que ficou de fora, não que algo deu errado`}
        >
          <ul className={styles.list} aria-label="Limitações informativas">
            {informative.map((item) => (
              <li key={item.code}>{item.message}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
    </div>
  );
}

export function ActionOutcomes({ actions }: { actions: NonNullable<Result['actions']> }) {
  return (
    <PageSection title="Ações">
      <ul className={styles.list}>
        {actions.map((action) => (
          <li key={action.id} className={styles.row}>
            {action.summary}: {actionStatusLabel(action.status)}
            {action.target ? <span className={styles.path}> {action.target}</span> : null}
          </li>
        ))}
      </ul>
    </PageSection>
  );
}
