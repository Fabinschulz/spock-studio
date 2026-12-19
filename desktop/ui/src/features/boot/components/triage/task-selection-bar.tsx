import { Button, Checkbox } from '@mariliz/ui-kit';

import styles from './task-selection-bar.module.scss';

interface TaskSelectionBarProps {
  /** Quantas tarefas a lista mostra com os filtros de agora. */
  shown: number;
  /** Quantas dessas já estão marcadas. */
  shownChecked: number;
  /** Quantas estão marcadas no total, inclusive as que o filtro esconde. */
  checked: number;
  planOpen: boolean;
  onToggleAll: () => void;
  onClear: () => void;
  onPlan: () => void;
  /** Com uma só tarefa marcada o caminho é o de sempre: abrir o pedido de engenharia com ela. */
  onOpenOne: () => void;
}

function countText(checked: number, hidden: number): string {
  if (checked === 0) return 'Nenhuma tarefa marcada';
  const base = checked === 1 ? '1 tarefa marcada' : `${checked} tarefas marcadas`;
  if (hidden === 0) return base;
  return `${base} (${hidden === 1 ? '1 fora' : `${hidden} fora`} do filtro atual)`;
}

/**
 * Marcar uma, várias ou todas as tarefas da lista (respeitando o filtro). A contagem é um aviso falado: o leitor de tela a anuncia a
 * cada marca. Uma tarefa abre o pedido como antes; duas ou mais só se planejam, sem iniciar nenhuma execução.
 */
export function TaskSelectionBar({
  shown,
  shownChecked,
  checked,
  planOpen,
  onToggleAll,
  onClear,
  onPlan,
  onOpenOne
}: TaskSelectionBarProps) {
  const all = shown > 0 && shownChecked === shown;
  return (
    <div className={styles.bar} role="group" aria-label="Seleção de tarefas">
      <Checkbox
        size="small"
        label={all ? 'Desmarcar as tarefas da lista' : 'Marcar todas as tarefas da lista'}
        checked={all}
        indeterminate={shownChecked > 0 && !all}
        disabled={shown === 0}
        onChange={onToggleAll}
      />
      <p className={styles.count} role="status" aria-live="polite">
        {countText(checked, checked - shownChecked)}
      </p>
      <div className={styles.actions}>
        {checked > 0 ? (
          <Button variant="text" size="small" onClick={onClear}>
            Limpar seleção
          </Button>
        ) : null}
        {checked === 1 ? (
          <Button variant="contained" size="small" onClick={onOpenOne}>
            Abrir pedido com esta tarefa
          </Button>
        ) : null}
        {checked >= 2 && !planOpen ? (
          <Button variant="contained" size="small" onClick={onPlan}>
            Planejar as {checked} selecionadas
          </Button>
        ) : null}
      </div>
    </div>
  );
}
