import type { AskKind } from '@/features/ask';
import { orderByProfile, useOnboarding, usageProfile } from '@/shared/usage-profile';
import { Button } from '@mariliz/ui-kit';

import styles from './quick-starts.module.scss';

/** Um começo de conversa: preenche o campo (a pessoa edita e envia) ou faz uma consulta direta do projeto. */
export interface QuickStart {
  id: string;
  label: string;
  /** Texto que entra no campo; a frase termina onde a pessoa deve continuar. */
  text?: string;
  kind?: AskKind;
  /** Consulta que o Spock faz de imediato no projeto, sem digitar nada. */
  run?: { text: string; capabilityId?: string };
}

/** A consulta de tarefas abertas do projeto: a mesma pelo atalho sob o campo e pelo cartão de recursos. */
export const TASKS_QUERY = { text: 'Liste as tarefas abertas do projeto', capabilityId: 'management.open_items' };

export const QUICK_STARTS: readonly QuickStart[] = [
  { id: 'bug', label: 'Investigar um bug', text: 'Investigue este bug: ', kind: 'request' },
  {
    id: 'tasks',
    label: 'Listar tarefas',
    run: TASKS_QUERY
  },
  { id: 'implement', label: 'Preparar implementação', text: 'Prepare a implementação de ', kind: 'request' },
  {
    id: 'analyze',
    label: 'Analisar projeto',
    text: 'Quais são os principais problemas de arquitetura deste projeto?',
    kind: 'agent'
  }
];

interface QuickStartsProps {
  onFill: (start: QuickStart) => void;
  onRun: (run: NonNullable<QuickStart['run']>) => void;
  busy?: boolean;
}

/**
 * Quatro atalhos curtos sob o campo, na ordem do perfil de uso. Nenhum envia nada por conta própria, exceto a consulta de
 * tarefas, que só lê.
 */
export function QuickStarts({ onFill, onRun, busy = false }: QuickStartsProps) {
  const { profile } = useOnboarding();
  const starts = orderByProfile(QUICK_STARTS, usageProfile(profile));
  return (
    <ul className={styles.row} aria-label="Sugestões para começar">
      {starts.map((start) => (
        <li key={start.id}>
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            className={styles.chip}
            disabled={busy && Boolean(start.run)}
            onClick={() => (start.run ? onRun(start.run) : onFill(start))}
          >
            {start.label}
          </Button>
        </li>
      ))}
    </ul>
  );
}
