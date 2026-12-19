import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField, PageSection, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { ImpactItem, PlanScenario, RegressionSuggestion } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import {
  impactConfidenceLabel,
  impactNatureLabel,
  impactSourcesLabel,
  regressionReasonLabel,
  surfaceRefLabel
} from '../../domain/labels';
import { canOpenPath } from '../../domain/plan-draft';
import { readRegression } from '../../service/assessment-api';
import styles from './plan.module.scss';
import commonStyles from '../common/common.module.scss';

interface RegressionPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  /** Os cenários do plano em edição, para dar nome aos que cobrem cada item. */
  scenarios: PlanScenario[];
  /** Cria, no rascunho do plano, um cenário de partida para uma tela. Ausente quando o plano não pode ser editado. */
  onCreateScenario?: (path: string, origin: string) => void;
}

/**
 * A análise de impacto: do que mudou no git e do mapa de rotas, o que foi afetado (e se isso foi lido ou deduzido), quais cenários do
 * plano vale rodar de novo e quais telas mudaram sem cenário. É só uma sugestão calculada na hora pelo motor, sem modelo: nada é
 * guardado e nada é executado por aqui. Criar um cenário a partir de um item só mexe no rascunho do plano, que a pessoa revisa e salva.
 */
export function RegressionPanel({
  client,
  projectId,
  assessmentId,
  scenarios,
  onCreateScenario
}: RegressionPanelProps) {
  const [base, setBase] = useState('');
  const [result, setResult] = useState<RegressionSuggestion | null>(null);
  const action = useAction(() => undefined);

  const analyze = () =>
    action.run(async () => {
      setResult(await readRegression(client, projectId, assessmentId, base));
    }, 'Não foi possível comparar as alterações com o plano.');

  return (
    <PageSection
      title="Impacto da mudança e o que rodar de novo"
      description="Cruza o que mudou no projeto com o mapa de rotas e diz o que foi afetado, quais cenários do plano vale rodar de novo e quais telas mudaram sem cenário. Cada item diz se foi lido ou deduzido. É uma sugestão: nada é executado."
    >
      <InputField
        label="Comparar com (branch, tag ou commit)"
        fullWidth
        value={base}
        onChange={(event) => setBase(event.target.value)}
        helperText="Vazio compara as alterações locais, ainda sem commit."
        slotProps={{ htmlInput: { spellCheck: false } }}
      />
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <div className={commonStyles.actions}>
        <Button type="button" variant="outlined" disabled={action.busy} onClick={() => void analyze()}>
          {action.busy ? 'Lendo as alterações…' : 'Sugerir o que rodar de novo'}
        </Button>
      </div>
      {result ? <Suggestion suggestion={result} scenarios={scenarios} onCreateScenario={onCreateScenario} /> : null}
    </PageSection>
  );
}

const itemKey = (item: { file: string; line: number; method: string | null; path: string | null }) =>
  `${item.file}:${item.line}:${item.method ?? ''}:${item.path ?? ''}`;

function Suggestion({
  suggestion,
  scenarios,
  onCreateScenario
}: {
  suggestion: RegressionSuggestion;
  scenarios: PlanScenario[];
  onCreateScenario?: (path: string, origin: string) => void;
}) {
  const source = suggestion.base ? `contra ${suggestion.base}` : 'nas alterações locais';
  return (
    <div className={commonStyles.stack}>
      <div className={commonStyles.counts}>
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
        <h3>Cenários a rodar de novo</h3>
        {suggestion.rerun.length === 0 ? (
          <p className={commonStyles.muted}>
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
                <ul className={commonStyles.problems}>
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
          <p className={commonStyles.muted}>
            {`${plural(suggestion.untouched.length, 'cenário sem relação com a mudança', 'cenários sem relação com a mudança')}: ${suggestion.untouched.join(', ')}.`}
          </p>
        ) : null}
      </section>

      <section aria-label="Itens afetados">
        <h3>Itens afetados</h3>
        {suggestion.impact.length === 0 ? (
          <p className={commonStyles.muted}>Nenhuma tela ou endpoint do mapa foi tocado pelo que mudou.</p>
        ) : (
          <>
            {suggestion.uncovered.length === 0 ? (
              <p className={commonStyles.muted}>
                Toda tela ou endpoint que mudou no próprio código tem cenário no plano.
              </p>
            ) : null}
            <ul className={commonStyles.problems} aria-label="Itens afetados pela mudança">
              {suggestion.impact.map((entry) => (
                <ImpactEntry
                  key={`${itemKey(entry.item)}:${entry.reason}`}
                  entry={entry}
                  scenarios={scenarios}
                  onCreateScenario={onCreateScenario}
                />
              ))}
            </ul>
          </>
        )}
      </section>

      {suggestion.unknown.length > 0 ? (
        <section aria-label="Perguntas em aberto">
          <h3>Perguntas em aberto</h3>
          <p className={commonStyles.muted}>
            O caminho destes itens é montado em tempo de execução: o motor não sabe se a mudança os afeta, e por isso
            não sugere cenário. Quem conhece o código decide.
          </p>
          <ul className={commonStyles.problems}>
            {suggestion.unknown.map((item) => (
              <li
                key={itemKey(item)}
              >{`${surfaceRefLabel(item)} (${item.file}:${item.line}): qual cenário cobre isto?`}</li>
            ))}
          </ul>
        </section>
      ) : null}

      <p className={commonStyles.muted}>{`Mapa lido em ${formatEngineDate(suggestion.mapScannedAt)}.`}</p>
      <ul className={commonStyles.problems}>
        {suggestion.limitations.map((limit) => (
          <li key={limit}>{limit}</li>
        ))}
      </ul>
    </div>
  );
}

function ImpactEntry({
  entry,
  scenarios,
  onCreateScenario
}: {
  entry: ImpactItem;
  scenarios: PlanScenario[];
  onCreateScenario?: (path: string, origin: string) => void;
}) {
  const label = surfaceRefLabel(entry.item);
  const linked = entry.scenarioIds.map((id) => scenarios.find((scenario) => scenario.id === id)?.title ?? id);
  const gap = linked.length === 0;
  const path = entry.item.kind === 'page' && canOpenPath(entry.item.path) ? entry.item.path : null;
  return (
    <li className={styles.impactItem}>
      <span>
        <strong>{label}</strong>
        {` (${entry.item.file}:${entry.item.line}) `}
        <StatusChip tone={entry.nature === 'fact' ? 'info' : 'neutral'}>
          {impactNatureLabel(entry.nature)}
        </StatusChip>{' '}
        <StatusChip>{impactConfidenceLabel(entry.confidence)}</StatusChip>
      </span>
      <span className={commonStyles.muted}>
        {`${regressionReasonLabel(entry.reason)}. Fonte: ${impactSourcesLabel(entry.sources)}.`}
        {entry.nature === 'inference' ? ' Dedução: o motor não sabe se a mudança afeta este item.' : ''}
      </span>
      {gap ? (
        <span>
          <StatusChip tone="warning">Sem cenário</StatusChip>
          {' Lacuna de cobertura: nada no plano percorre este item. '}
          {path && onCreateScenario ? (
            <Button
              type="button"
              variant="text"
              size="small"
              aria-label={`Criar cenário para ${label}`}
              onClick={() => onCreateScenario(path, `${label}, mudou no diff`)}
            >
              Criar cenário no rascunho
            </Button>
          ) : null}
        </span>
      ) : (
        <span className={commonStyles.muted}>{`Cenários: ${linked.join(', ')}.`}</span>
      )}
    </li>
  );
}
