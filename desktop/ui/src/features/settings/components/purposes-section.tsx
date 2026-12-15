import { EmptyState, PageSection } from '@/shared/components';
import type { ModelConnection, ModelPurpose } from '@/shared/schema';
import { SelectField } from '@mariliz/ui-kit';
import { useState } from 'react';

import { defaultModelOf, hasFreeModels, purposeModelOptions, type PurposeOption } from '../domain/provider-labels';
import type { Feedback } from '../hooks/use-model-settings';
import { useRefocus } from '../hooks/use-refocus';
import { ActionFeedback } from './action-feedback';
import styles from './purposes-section.module.scss';

interface PurposesSectionProps {
  connection: ModelConnection;
  busy: boolean;
  feedback: Feedback | null;
  onChoose: (purpose: ModelPurpose, model: string | null) => Promise<boolean>;
}

export function PurposesSection({ connection, busy, feedback, onChoose }: PurposesSectionProps) {
  const [freeOnly, setFreeOnly] = useState(false);
  const showFreeFilter = hasFreeModels(connection);
  const defaultModel = defaultModelOf(connection);

  return (
    <PageSection
      title="Modelo por finalidade"
      description="Cada tarefa pode usar um modelo de qualquer provedor com chave. O limite de gasto fica na seção seguinte."
    >
      {connection.configured ? (
        <>
          {showFreeFilter ? (
            <label className={styles.freeFilter}>
              <input
                type="checkbox"
                checked={freeOnly}
                disabled={busy}
                onChange={(event) => setFreeOnly(event.target.checked)}
              />{' '}
              Somente modelos grátis do OpenRouter
            </label>
          ) : null}
          <ul className={styles.purposes}>
            {connection.purposes.map((purpose) => (
              <PurposeRow
                key={purpose.id}
                purpose={purpose}
                options={purposeModelOptions(connection, freeOnly, purpose.model)}
                busy={busy}
                feedback={feedback}
                onChoose={(model) => onChoose(purpose, model === defaultModel ? null : model)}
              />
            ))}
          </ul>
        </>
      ) : (
        <EmptyState>Depois de conectar um provedor, você escolhe aqui o modelo de cada tarefa.</EmptyState>
      )}
    </PageSection>
  );
}

interface PurposeRowProps {
  purpose: ModelPurpose;
  options: PurposeOption[];
  busy: boolean;
  feedback: Feedback | null;
  onChoose: (model: string) => Promise<boolean>;
}

function PurposeRow({ purpose, options, busy, feedback, onChoose }: PurposeRowProps) {
  const { target, after } = useRefocus<{ focus: () => void }>(busy);

  return (
    <li className={styles.purpose}>
      <SelectField
        label={purpose.label}
        size="small"
        fullWidth
        inputRef={target}
        value={purpose.model}
        disabled={busy}
        onChange={(event) => void after(onChoose(String(event.target.value)))}
        options={options}
      />
      <p className={styles.hint}>{purpose.description}</p>
      <ActionFeedback feedback={feedback} target={`purpose:${purpose.id}`} />
    </li>
  );
}
