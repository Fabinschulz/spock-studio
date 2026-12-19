import { Disclosure, MetricGrid, MetricItem, PageSection, StatusChip } from '@/shared/components';
import type { HistoryCoverage } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { coverageResultLabel, coverageResultTone, rateLabel, surfaceKindLabel } from '../../domain/labels';
import styles from './history.module.scss';
import commonStyles from '../common/common.module.scss';

interface CoverageSectionProps {
  coverage: HistoryCoverage | null;
  /** Abre a avaliação em que a cobertura foi calculada. */
  onOpen: (assessmentId: string) => void;
}

const where = (item: HistoryCoverage['items'][number]['item']): string =>
  item.method ? `${item.method} ${item.path ?? ''}`.trim() : (item.path ?? item.file);

/**
 * A cobertura do mapa e os três sinais de risco de cada item: quantas vezes o arquivo mudou, se há cenário e o
 * último resultado. Os sinais ficam lado a lado de propósito: somá-los numa nota esconderia qual deles é o problema.
 */
export function CoverageSection({ coverage, onOpen }: CoverageSectionProps) {
  if (coverage === null) {
    return (
      <PageSection title="Cobertura e risco">
        <p className={commonStyles.muted}>
          Nenhuma avaliação deste projeto tem o mapa de rotas lido ainda. Sem o mapa não há cobertura. Leia o mapa na
          etapa “Conhecer o sistema”.
        </p>
      </PageSection>
    );
  }
  const { summary } = coverage;
  return (
    <PageSection title="Cobertura e risco">
      <p className={commonStyles.muted}>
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

      <MetricGrid aria-label="Cobertura do mapa" density="compact">
        <MetricItem
          label="Cobertura"
          value={rateLabel(summary.rate)}
          hint={`${summary.covered} de ${summary.total}`}
          tone={summary.covered > 0 ? 'success' : 'neutral'}
        />
        <MetricItem label="Telas" value={summary.pagesCovered} hint={`de ${summary.pages}`} />
        <MetricItem label="Endpoints" value={summary.endpointsCovered} hint={`de ${summary.endpoints}`} />
        <MetricItem label="Com cenário" value={summary.withScenario} hint={`de ${summary.total}`} />
        {summary.outOfCalculation > 0 ? (
          <MetricItem label="Fora da conta" value={summary.outOfCalculation} tone="warning" />
        ) : null}
      </MetricGrid>

      {coverage.formula || coverage.limitations.length > 0 ? (
        <Disclosure summary="Fórmula e limites desta cobertura">
          {coverage.formula ? <p className={commonStyles.muted}>{coverage.formula}</p> : null}
          {coverage.limitations.length > 0 ? (
            <ul className={styles.limits} aria-label="Limites desta cobertura">
              {coverage.limitations.map((limit) => (
                <li key={limit}>{limit}</li>
              ))}
            </ul>
          ) : null}
        </Disclosure>
      ) : null}

      <RiskTable coverage={coverage} />
    </PageSection>
  );
}

function RiskTable({ coverage }: { coverage: HistoryCoverage }) {
  if (coverage.items.length === 0) {
    return <p className={commonStyles.muted}>O mapa não tem tela nem endpoint com caminho conhecido.</p>;
  }
  return (
    <>
      <p className={commonStyles.muted}>
        {`Três sinais por item, sem nota: mudanças no git, cenário e pior resultado. Ordem: falhas, sem cenário, mais mudaram. ${
          coverage.itemsShown < coverage.summary.total
            ? `Mostrando ${coverage.itemsShown} de ${plural(coverage.summary.total, 'item', 'itens')}.`
            : ''
        }`}
      </p>
      <div className={commonStyles.tableWrap}>
        <table className={commonStyles.table}>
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
                  <span className={commonStyles.muted}>{surfaceKindLabel(entry.item.kind)}</span>
                  <br />
                  <span className={commonStyles.mono}>{where(entry.item)}</span>
                </td>
                <td>
                  <span className={commonStyles.mono}>{`${entry.item.file}:${entry.item.line}`}</span>
                </td>
                <td>{entry.changes === null ? <span className={commonStyles.muted}>não lido</span> : entry.changes}</td>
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
