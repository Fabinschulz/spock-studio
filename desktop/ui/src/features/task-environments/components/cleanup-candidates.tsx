import type { CleanupPlan } from '@/shared/schema';
import { Checkbox } from '@mariliz/ui-kit';
import { useId } from 'react';

import {
  cloneLabel,
  idleText,
  isSelected,
  MAX_BATCH,
  selectedCount,
  workspaceLabel,
  type ItemKind,
  type Selection
} from '../domain/environment-cleanup';
import styles from './environment-cleanup.module.scss';

interface CleanupCandidatesProps {
  plan: CleanupPlan;
  selection: Selection;
  /** A lista não muda enquanto o motor lê ou apaga. */
  disabled: boolean;
  onToggle: (kind: ItemKind, id: string) => void;
}

/** O que está abandonado e seguro de apagar. Nada vem marcado: quem escolhe o que sai é a pessoa. */
export function CleanupCandidates({ plan, selection, disabled, onToggle }: CleanupCandidatesProps) {
  const atLimit = selectedCount(selection) >= MAX_BATCH;

  return (
    <div className={styles.groups}>
      {plan.workspaces.length > 0 ? (
        <Group title="Ambientes de tarefa" hint="Cada um tem a pasta de trabalho e a branch local de uma tarefa.">
          {plan.workspaces.map((item) => (
            <li key={item.workspaceId}>
              <Checkbox
                label={workspaceLabel(item)}
                description={idleText(item.idleDays)}
                checked={isSelected(selection, 'workspace', item.workspaceId)}
                disabled={disabled || (atLimit && !isSelected(selection, 'workspace', item.workspaceId))}
                onChange={() => onToggle('workspace', item.workspaceId)}
              />
            </li>
          ))}
        </Group>
      ) : null}
      {plan.clones.length > 0 ? (
        <Group
          title="Cópias de repositório"
          hint="Repositórios que o Spock baixou para a pasta de dados dele. Saem só depois de um tempo maior parados."
        >
          {plan.clones.map((item) => (
            <li key={item.cloneId}>
              <Checkbox
                label={cloneLabel(item.repository)}
                description={idleText(item.idleDays)}
                checked={isSelected(selection, 'clone', item.cloneId)}
                disabled={disabled || (atLimit && !isSelected(selection, 'clone', item.cloneId))}
                onChange={() => onToggle('clone', item.cloneId)}
              />
            </li>
          ))}
        </Group>
      ) : null}
    </div>
  );
}

function Group({ title, hint, children }: { title: string; hint: string; children: React.ReactNode }) {
  const titleId = useId();
  return (
    <div role="group" aria-labelledby={titleId} className={styles.group}>
      <p id={titleId} className={styles.groupTitle}>
        {title}
      </p>
      <p className={styles.hint}>{hint}</p>
      <ul role="list" className={styles.items}>
        {children}
      </ul>
    </div>
  );
}
