import { cn } from '@/shared/utils';
import { AlertIcon, AssignmentIcon, IdeaIcon, LayersIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import { TASK_KIND_LABEL, type TaskKind } from '../domain/task-insights';
import styles from './task-kind-tag.module.scss';

const KIND_ICON: Record<TaskKind, ReactNode> = {
  bug: <AlertIcon fontSize="inherit" />,
  feature: <IdeaIcon fontSize="inherit" />,
  task: <AssignmentIcon fontSize="inherit" />,
  epic: <LayersIcon fontSize="inherit" />,
  other: <AssignmentIcon fontSize="inherit" />
};

/** Ícone de cada família, para o resumo e a linha falarem a mesma língua. */
export const taskKindIcon = (kind: TaskKind): ReactNode => KIND_ICON[kind];

interface TaskKindTagProps {
  kind: TaskKind;
  /** O texto que o provedor deu ao tipo ("Story", "Defeito"): a família destaca, mas o nome de origem não se perde. */
  label?: string;
}

/** O tipo da tarefa com ícone e texto: a cor reforça a leitura, mas quem não a vê lê o mesmo. */
export function TaskKindTag({ kind, label }: TaskKindTagProps) {
  return (
    <span className={cn(styles.tag, styles[kind])}>
      <span className={styles.icon} aria-hidden="true">
        {KIND_ICON[kind]}
      </span>
      {label?.trim() || TASK_KIND_LABEL[kind]}
    </span>
  );
}
