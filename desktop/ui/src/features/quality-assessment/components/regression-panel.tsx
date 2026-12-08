import type { EngineClient } from '@/shared/api';
import { InlineNotice, SectionCard, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { RegressionSuggestion } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button, TextField } from '@mariliz/ui-kit';
import { useState } from 'react';

import { regressionReasonLabel, surfaceRefLabel } from '../domain/labels';
import { readRegression } from '../service/assessment-api';
import styles from './assessment.module.scss';

interface RegressionPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
}

/**
 * A regressão pelo diff: do que mudou no git e do mapa de rotas, quais cenários do plano vale rodar de novo e quais telas mudaram sem
 * cenário. É só uma sugestão calculada na hora pelo motor, sem modelo: nada é guardado e nada é executado por aqui.
 */
export function RegressionPanel({ client, projectId, assessmentId }: RegressionPanelProps) {
  const [base, setBase] = useState('');
  const [result, setResult] = useState<RegressionSuggestion | null>(null);
  const action = useAction(() => undefined);

  const analyze = () =>
    action.run(async () => {
      setResult(await readRegression(client, projectId, assessmentId, base));
    }, 'Não foi possível comparar as alterações com o plano.');

  return (
    <SectionCard title="O que rodar de novo (regressão pelo diff)">
      <p className={styles.muted}>
        Cruza o que mudou no projeto com o mapa de rotas e diz quais cenários do plano vale rodar de novo e quais telas
        mudaram sem cenário. É uma sugestão: nada é executado.
      </p>
      <TextField
        label="Comparar com (branch, tag ou commit)"
        fullWidth
        value={base}
        onChange={(event) => setBase(event.target.value)}
        helperText="Vazio compara as alterações locais, ainda sem commit."
        slotProps={{ htmlInput: { spellCheck: false } }}
      />
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <div className={styles.actions}>
        <Button type="button" variant="outlined" disabled={action.busy} onClick={() => void analyze()}>
          {action.busy ? 'Lendo as alterações…' : 'Sugerir o que rodar de novo'}
        </Button>
      </div>
      {result ? <Suggestion suggestion={result} /> : null}
    </SectionCard>
  );
}

function Suggestion({ suggestion }: { suggestion: RegressionSuggestion }) {
  const source = suggestion.base ? `contra ${suggestion.base}` : 'nas alterações locais';
  return (
    <div className={styles.stack}>
      <div className={styles.counts}>
        <StatusChip>{`${plural(suggestion.changedFiles, 'arquivo alterado', 'arquivos alterados')} ${source}`}</StatusChip>
        <StatusChip tone={suggestion.rerun.length > 0 ? 'warning' : 'success'}>
          {plural(suggestion.rerun.length, 'cenário a rodar', 'cenários a rodar')}
        </StatusChip>
        {suggestion.uncovered.length > 0 ? (
          <StatusChip tone="warning">
            {plural(suggestion.uncovered.length, 'item sem cenário', 'itens sem cenário')}
          </StatusChip>
        ) : null}
      </div>

      <section aria-label="Cenários a rodar de novo">
        <h4>Cenários a rodar de novo</h4>
        {suggestion.rerun.length === 0 ? (
          <p className={styles.muted}>
            {suggestion.planHash === null
              ? 'Esta avaliação não tem plano de testes: não há cenário a sugerir.'
              : 'Nenhum cenário do plano passa pelo que mudou.'}
          </p>
        ) : (
          <ul className={styles.steps}>
            {suggestion.rerun.map((scenario) => (
              <li key={scenario.scenarioId}>
                <StatusChip tone={scenario.strength === 'direct' ? 'warning' : 'info'}>
                  {scenario.strength === 'direct' ? 'Direto' : 'Relacionado'}
                </StatusChip>{' '}
                <strong>{scenario.title}</strong>
                <ul className={styles.problems}>
                  {scenario.because.map((entry) => (
                    <li
                      key={`${entry.item.file}:${entry.item.line}:${entry.item.method ?? ''}:${entry.item.path ?? ''}`}
                    >
                      {`${surfaceRefLabel(entry.item)} (${entry.item.file}:${entry.item.line}): ${regressionReasonLabel(entry.reason)}`}
                    </li>
                  ))}
                </ul>
              </li>
            ))}
          </ul>
        )}
        {suggestion.untouched.length > 0 ? (
          <p className={styles.muted}>
            {`${plural(suggestion.untouched.length, 'cenário sem relação com a mudança', 'cenários sem relação com a mudança')}: ${suggestion.untouched.join(', ')}.`}
          </p>
        ) : null}
      </section>

      <section aria-label="Mudou sem cenário">
        <h4>Mudou sem cenário</h4>
        {suggestion.uncovered.length === 0 ? (
          <p className={styles.muted}>Toda tela ou endpoint que mudou no próprio código tem cenário no plano.</p>
        ) : (
          <ul className={styles.problems}>
            {suggestion.uncovered.map((entry) => (
              <li key={`${entry.item.file}:${entry.item.line}:${entry.item.method ?? ''}:${entry.item.path ?? ''}`}>
                {`${surfaceRefLabel(entry.item)} (${entry.item.file}:${entry.item.line}): ${regressionReasonLabel(entry.reason)}`}
              </li>
            ))}
          </ul>
        )}
      </section>

      <p className={styles.muted}>{`Mapa lido em ${formatEngineDate(suggestion.mapScannedAt)}.`}</p>
      <ul className={styles.problems}>
        {suggestion.limitations.map((limit) => (
          <li key={limit}>{limit}</li>
        ))}
      </ul>
    </div>
  );
}
