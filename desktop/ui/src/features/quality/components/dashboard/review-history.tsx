import { EmptyState, StatusChip } from '@/shared/components';
import type { Review, ReviewSummary } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import {
  change,
  evolution,
  historyWith,
  previousComparable,
  problemCount,
  trendOf,
  type Trend
} from '../../domain/review-metrics';
import styles from '../../review-dashboard.module.scss';
import { VERDICT } from '../../domain/verdict';
import { EvolutionChart } from './review-charts';

const shortHash = (hash: string | null) => (hash ?? '?').slice(0, 7);

export function modeLabel(item: Pick<ReviewSummary, 'mode' | 'base' | 'head'>) {
  if (item.mode === 'branch') return `Branch contra ${item.base ?? '?'}`;
  if (item.mode === 'commit') return `Commit ${shortHash(item.head)}`;
  return 'Alterações locais';
}

const TREND: Record<Trend, { tone: 'success' | 'danger' | 'neutral'; label: string }> = {
  improving: { tone: 'success', label: 'Melhorando' },
  worsening: { tone: 'danger', label: 'Piorando' },
  stable: { tone: 'neutral', label: 'Estável' }
};

/** O texto vai com a seta: quem não distingue as cores lê o sentido. */
function versus(current: ReviewSummary, previous: ReviewSummary | null): string {
  if (previous === null) return 'Sem revisão anterior comparável';
  const { delta, direction } = change(problemCount(previous.counts), problemCount(current.counts));
  if (direction === 'same') return 'Igual à anterior';
  return direction === 'up' ? `▲ ${delta} a mais` : `▼ ${Math.abs(delta)} a menos`;
}

/**
 * O histórico guardado neste computador. A evolução e a comparação só existem entre revisões do mesmo tipo (as alterações
 * locais, ou a mesma branch contra a mesma base): um commit não se compara com outro, e nenhuma projeção é feita.
 */
export function ReviewHistory({
  list,
  open,
  selected,
  disabled,
  onOpen
}: {
  list: ReviewSummary[];
  /** A revisão na tela; define com quais outras ela se compara. */
  open: Review | null;
  selected?: string;
  disabled: boolean;
  onOpen: (id: string) => void;
}) {
  if (list.length === 0) {
    return (
      <EmptyState title="Nenhuma revisão ainda">
        Faça a primeira revisão das alterações locais neste projeto.
      </EmptyState>
    );
  }
  const sorted = [...list].sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt));
  const known = open ? historyWith(list, open) : list;
  const points = open ? evolution(known, open) : [];
  const trend = trendOf(points);

  return (
    <div className={styles.dashboard}>
      {trend ? (
        <p className={styles.historyHead}>
          <strong>Tendência:</strong>
          <StatusChip tone={TREND[trend].tone}>{TREND[trend].label}</StatusChip>
          <span className={styles.note}>
            Compara só as duas últimas revisões do mesmo tipo que a aberta, pelo total de problemas.
          </span>
        </p>
      ) : (
        <p className={styles.note}>
          A evolução aparece quando há duas revisões do mesmo tipo (alterações locais, ou a mesma branch contra a mesma
          base). Um commit não se compara com outro.
        </p>
      )}
      <EvolutionChart points={points} />

      <div className={styles.tableScroll}>
        <table className={styles.table}>
          <caption>
            Da mais recente para a mais antiga. A variação é no total de problemas (confirmados e a conferir).
          </caption>
          <thead>
            <tr>
              <th scope="col">Data</th>
              <th scope="col">Resultado</th>
              <th scope="col">Tipo</th>
              <th scope="col" className={styles.numeric}>
                Problemas
              </th>
              <th scope="col">Contra a anterior</th>
              <th scope="col">
                <span className="visually-hidden">Abrir</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {sorted.map((item) => {
              const when = new Date(item.createdAt).toLocaleString('pt-BR');
              return (
                <tr key={item.id}>
                  <th scope="row">{when}</th>
                  <td>
                    <StatusChip tone={VERDICT[item.verdict].tone}>{VERDICT[item.verdict].label}</StatusChip>
                  </td>
                  <td>{modeLabel(item)}</td>
                  <td className={styles.numeric}>
                    {problemCount(item.counts)}
                    <span className="visually-hidden"> problemas, {item.counts.findings} achados no total</span>
                  </td>
                  <td>{versus(item, previousComparable(known, item))}</td>
                  <td>
                    <Button
                      type="button"
                      size="small"
                      variant="text"
                      disabled={disabled || item.id === selected}
                      onClick={() => onOpen(item.id)}
                      aria-label={`Abrir a revisão de ${when}`}
                    >
                      {item.id === selected ? 'Aberta' : 'Abrir'}
                    </Button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}
