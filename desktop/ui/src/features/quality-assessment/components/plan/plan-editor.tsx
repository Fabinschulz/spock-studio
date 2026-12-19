import { InlineNotice } from '@/shared/components';
import type { PlanDocument, PlanProblem } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import {
  addStep,
  moveStep,
  removeScenario,
  removeStep,
  retitleScenario,
  setScenarioMeta,
  stepsOf
} from '../../domain/plan-draft';
import styles from '../common/common.module.scss';
import { ProblemList } from './problem-list';
import { ScenarioEditor } from './scenario-editor';

interface PlanEditorProps {
  /** Sem plano ainda: o editor só explica de onde ele vem. */
  draft: PlanDocument | null;
  readOnly: boolean;
  dirty: boolean;
  problems: PlanProblem[];
  saving: { busy: boolean; error: string | null; notice: { text: string } | null };
  onEdit: (change: (plan: PlanDocument) => PlanDocument) => void;
  onSave: () => void;
  onDiscard: () => void;
}

/** Os cenários do rascunho, um editor por cenário, e o salvar: o motor confere tudo e devolve os problemas de uma vez. */
export function PlanEditor({ draft, readOnly, dirty, problems, saving, onEdit, onSave, onDiscard }: PlanEditorProps) {
  if (draft === null) {
    return (
      <p className={styles.muted}>
        Esta avaliação ainda não tem plano. Use o plano que o agente gravou, ou peça a ele para preparar um com{' '}
        <span className={styles.mono}>spock_assessment_plan_prepare</span>.
      </p>
    );
  }
  return (
    <>
      <p className={styles.muted}>
        {`${plural(draft.scenarios.length, 'cenário', 'cenários')} e ${plural(stepsOf(draft), 'passo', 'passos')}. O plano só usa o vocabulário fechado do Spock: nenhum comando e nenhum seletor livre.`}
      </p>
      {draft.scenarios.map((scenario) => (
        <ScenarioEditor
          key={scenario.id}
          scenario={scenario}
          readOnly={readOnly}
          onRetitle={(title) => onEdit((plan) => retitleScenario(plan, scenario.id, title))}
          onMeta={(patch) => onEdit((plan) => setScenarioMeta(plan, scenario.id, patch))}
          onRemove={() => onEdit((plan) => removeScenario(plan, scenario.id))}
          onRemoveStep={(index) => onEdit((plan) => removeStep(plan, scenario.id, index))}
          onMoveStep={(index, direction) => onEdit((plan) => moveStep(plan, scenario.id, index, direction))}
          onAddStep={(step) => onEdit((plan) => addStep(plan, scenario.id, step))}
        />
      ))}
      {saving.error ? <InlineNotice tone="danger">{saving.error}</InlineNotice> : null}
      {saving.notice ? <InlineNotice tone="success">{saving.notice.text}</InlineNotice> : null}
      {problems.length > 0 ? <ProblemList problems={problems} /> : null}
      <div className={styles.actions}>
        <Button type="button" variant="contained" disabled={!dirty || saving.busy || readOnly} onClick={onSave}>
          {saving.busy ? 'Conferindo o plano…' : 'Salvar plano'}
        </Button>
        {dirty ? (
          <Button type="button" variant="outlined" disabled={saving.busy} onClick={onDiscard}>
            Descartar alterações
          </Button>
        ) : null}
      </div>
    </>
  );
}
