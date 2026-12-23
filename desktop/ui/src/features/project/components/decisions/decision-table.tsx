import { ScrollRegion } from '@/shared/components';
import type { DecisionSummary } from '@/shared/schema';
import { formatEngineDate, plural, runKindLabel, runStateLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { Fragment, useState } from 'react';

import { originKey, originLabel } from '../../domain/decision-filters';
import { DestinationDetails } from '../modernization/destination-details';
import styles from './decision-table.module.scss';

/** Teto de linhas na tela; o resto entra de `ROW_STEP` em `ROW_STEP` por "Ver mais". */
export const DECISION_ROW_CAP = 30;
const ROW_STEP = 30;

/** Uma linha por decisão, da mais recente para a mais antiga; abrir a linha mostra o texto, o motivo e as execuções ligadas. */
export function DecisionTable({ decisions }: { decisions: readonly DecisionSummary[] }) {
  const [visible, setVisible] = useState(DECISION_ROW_CAP);
  const [openId, setOpenId] = useState<string | null>(null);
  const shown = decisions.slice(0, visible);
  const remaining = decisions.length - shown.length;

  return (
    <>
      <ScrollRegion className={styles.scroll} label="Tabela de decisões">
        <table className={styles.table}>
          <caption className="visually-hidden">Decisões registradas, da mais recente para a mais antiga.</caption>
          <thead>
            <tr>
              <th scope="col">Data</th>
              <th scope="col">Decisão</th>
              <th scope="col">Origem</th>
              <th scope="col">Execuções</th>
            </tr>
          </thead>
          <tbody>
            {shown.map((decision) => {
              const open = openId === decision.id;
              const detailId = `decision-detail-${decision.id}`;
              return (
                <Fragment key={decision.id}>
                  <tr>
                    <td className={styles.nowrap}>
                      <time dateTime={decision.recordedAt}>{formatEngineDate(decision.recordedAt)}</time>
                    </td>
                    <th scope="row">
                      <button
                        type="button"
                        className={styles.title}
                        aria-expanded={open}
                        aria-controls={open ? detailId : undefined}
                        onClick={() => setOpenId(open ? null : decision.id)}
                      >
                        {decision.title}
                      </button>
                    </th>
                    <td>{originLabel(originKey(decision))}</td>
                    <td className={styles.nowrap}>
                      {decision.runs.length === 0 ? 'Nenhuma' : plural(decision.runs.length, 'execução', 'execuções')}
                    </td>
                  </tr>
                  {open ? (
                    <tr>
                      <td colSpan={4} id={detailId} className={styles.detail}>
                        <p>{decision.decision}</p>
                        {decision.rationale ? <p className={styles.muted}>Por quê: {decision.rationale}</p> : null}
                        {decision.supersededBy ? (
                          <p className={styles.muted}>
                            Substituída por {decision.supersededBy}: não é mais o destino que vale.
                          </p>
                        ) : null}
                        {decision.destination ? <DestinationDetails destination={decision.destination} /> : null}
                        {decision.supersedes ? (
                          <p className={styles.muted}>Substitui a decisão {decision.supersedes}.</p>
                        ) : null}
                        {decision.runs.length > 0 ? (
                          <p className={styles.muted}>
                            Execuções relacionadas:{' '}
                            {decision.runs
                              .map((run) => `${runKindLabel(run.kind)} (${runStateLabel(run.state)})`)
                              .join(', ')}
                            .
                          </p>
                        ) : null}
                        <p className={styles.muted}>
                          {plural(decision.factCount, 'fato do dia guardado', 'fatos do dia guardados')} com a decisão.
                        </p>
                      </td>
                    </tr>
                  ) : null}
                </Fragment>
              );
            })}
          </tbody>
        </table>
      </ScrollRegion>
      {remaining > 0 ? (
        <div className={styles.more}>
          <span className={styles.muted}>
            Mostrando {shown.length} de {decisions.length} decisões.
          </span>
          <Button type="button" variant="outlined" onClick={() => setVisible((count) => count + ROW_STEP)}>
            Ver mais {Math.min(ROW_STEP, remaining)}
          </Button>
        </div>
      ) : null}
    </>
  );
}
