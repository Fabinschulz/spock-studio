import { SectionCard, StatusChip } from '@/shared/components';
import type { HistoryCoverage } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { coverageResultLabel, coverageResultTone, rateLabel, surfaceKindLabel } from '../domain/labels';
import styles from './assessment.module.scss';

interface CoverageSectionProps {
  coverage: HistoryCoverage | null;
  /** Abre a avaliação em que a cobertura foi calculada. */
  onOpen: (assessmentId: string) => void;
}

const where = (item: HistoryCoverage['items'][number]['item']): string =>
  item.method ? `${item.method} ${item.path ?? ''}`.trim() : (item.path ?? item.file);

/**
 * A cobertura do mapa e os três sinais de risco de cada item (QD-13): quantas vezes o arquivo mudou, se há cenário e o
 * último resultado. Os sinais ficam lado a lado de propósito: somá-los numa nota esconderia qual deles é o problema.
 */
export function CoverageSection({ coverage, onOpen }: CoverageSectionProps) {
  if (coverage === null) {
    return (
      <SectionCard title="Cobertura e risco">
        <p className={styles.muted}>
          Nenhuma avaliação deste projeto tem o mapa de rotas lido ainda: sem o mapa não há como dizer quais telas e
          endpoints existem, então não há cobertura para mostrar. O mapa é lido na etapa “Conhecer o sistema”.
        </p>
      </SectionCard>
    );
  }
  const { summary } = coverage;
  return (
    <SectionCard title="Cobertura e risco">
      <p className={styles.muted}>
        {`Calculado sobre o mapa lido em ${formatEngineDate(coverage.mapScannedAt)}. `}
        <Button
          type="button"
          variant="text"
          size="small"
          aria-label={`Abrir a avaliação em que o mapa de ${formatEngineDate(coverage.mapScannedAt)} foi lido`}
          onClick={() => onOpen(coverage.assessmentId)}
        >
          Abrir a avaliação
        </Button>
      </p>

      <div className={styles.counts} role="group" aria-label="Cobertura do mapa">
        <StatusChip tone={summary.covered > 0 ? 'success' : 'neutral'}>
          {`Cobertura: ${rateLabel(summary.rate)} (${summary.covered} de ${summary.total})`}
        </StatusChip>
        <StatusChip>{`Telas: ${summary.pagesCovered} de ${summary.pages}`}</StatusChip>
        <StatusChip>{`Endpoints: ${summary.endpointsCovered} de ${summary.endpoints}`}</StatusChip>
        <StatusChip>{`Com cenário: ${summary.withScenario} de ${summary.total}`}</StatusChip>
        {summary.outOfCalculation > 0 ? (
          <StatusChip tone="warning">{`Fora da conta: ${summary.outOfCalculation}`}</StatusChip>
        ) : null}
      </div>
      <p className={styles.muted}>{coverage.formula}</p>

      {coverage.limitations.length > 0 ? (
        <ul className={styles.limits} aria-label="Limites desta cobertura">
          {coverage.limitations.map((limit) => (
            <li key={limit}>{limit}</li>
          ))}
        </ul>
      ) : null}

      <RiskTable coverage={coverage} />
    </SectionCard>
  );
}

function RiskTable({ coverage }: { coverage: HistoryCoverage }) {
  if (coverage.items.length === 0) {
    return <p className={styles.muted}>O mapa não tem tela nem endpoint com caminho conhecido.</p>;
  }
  return (
    <>
      <p className={styles.muted}>
        {`Três sinais por item, sem nota: quantas vezes o arquivo mudou no git, se há cenário e o pior resultado entre os cenários que passam por ele. Primeiro os que falharam, depois os sem cenário, depois os que mais mudaram. ${
          coverage.itemsShown < coverage.summary.total
            ? `Mostrando ${coverage.itemsShown} de ${plural(coverage.summary.total, 'item', 'itens')}.`
            : ''
        }`}
      </p>
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className="visually-hidden">Telas e endpoints do mapa com os três sinais de risco.</caption>
          <thead>
            <tr>
              <th scope="col">Item</th>
              <th scope="col">Arquivo</th>
              <th scope="col">Mudanças no git</th>
              <th scope="col">Cenário</th>
              <th scope="col">Último resultado</th>
            </tr>
          </thead>
          <tbody>
            {coverage.items.map((entry) => (
              <tr
                key={`${entry.item.kind}:${entry.item.method ?? ''}:${entry.item.path ?? ''}:${entry.item.file}:${entry.item.line}`}
              >
                <td>
                  <span className={styles.muted}>{surfaceKindLabel(entry.item.kind)}</span>
                  <br />
                  <span className={styles.mono}>{where(entry.item)}</span>
                </td>
                <td>
                  <span className={styles.mono}>{`${entry.item.file}:${entry.item.line}`}</span>
                </td>
                <td>{entry.changes === null ? <span className={styles.muted}>não lido</span> : entry.changes}</td>
                <td>{entry.hasScenario ? 'Tem' : 'Não tem'}</td>
                <td>
                  <StatusChip tone={coverageResultTone(entry.lastResult)}>
                    {coverageResultLabel(entry.lastResult)}
                  </StatusChip>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
