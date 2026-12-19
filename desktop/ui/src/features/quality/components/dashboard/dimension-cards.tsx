import { RatioMeter, StatusChip, SurfaceCard } from '@/shared/components';
import { plural } from '@/shared/utils';
import { Button, Disclosure } from '@mariliz/ui-kit';

import type { Dimension } from '../../domain/review-metrics';
import styles from '../../review-dashboard.module.scss';
import { VERDICT } from '../../domain/verdict';

/**
 * Uma dimensão por juiz. O estado, os critérios e os achados são os do juiz: não há nota por dimensão, porque nada no motor
 * a define. A lista dos achados abre na central, já filtrada.
 */
export function DimensionCards({
  dimensions,
  onShowFindings
}: {
  dimensions: readonly Dimension[];
  onShowFindings: (dimension: Dimension) => void;
}) {
  return (
    <ul className={styles.dimensions}>
      {dimensions.map((dimension) => {
        const verdict = VERDICT[dimension.verdict];
        const problems = dimension.findingIds.length;
        return (
          <li key={dimension.id}>
            <SurfaceCard as="div" className={styles.dimension}>
              <div className={styles.dimensionHead}>
                <h3>{dimension.name}</h3>
                <StatusChip tone={verdict.tone}>{verdict.label}</StatusChip>
              </div>
              <p className={styles.dimensionNumbers}>
                <span>{plural(dimension.criteria.length, 'critério', 'critérios')}</span>
                <span>{plural(problems, 'achado', 'achados')}</span>
              </p>
              {dimension.progress ? (
                <RatioMeter
                  value={dimension.progress.done / dimension.progress.total}
                  label={`Verificações do projeto aprovadas: ${dimension.progress.done} de ${dimension.progress.total}`}
                  valueText={`${dimension.progress.done} de ${dimension.progress.total} passaram`}
                  endLabel={String(dimension.progress.total)}
                />
              ) : null}
              <p className={styles.clamp}>{dimension.summary}</p>
              {dimension.criteria.length > 0 ? (
                <Disclosure summary="Critérios aplicados">
                  <ul className={styles.criteria}>
                    {dimension.criteria.map((criterion) => (
                      <li key={criterion}>{criterion}</li>
                    ))}
                  </ul>
                </Disclosure>
              ) : null}
              {problems > 0 ? (
                <div className={styles.dimensionActions}>
                  <Button
                    type="button"
                    size="small"
                    variant="outlined"
                    color="inherit"
                    onClick={() => onShowFindings(dimension)}
                    aria-label={`Ver os ${plural(problems, 'achado', 'achados')} de ${dimension.name}`}
                  >
                    Ver achados
                  </Button>
                </div>
              ) : null}
            </SurfaceCard>
          </li>
        );
      })}
    </ul>
  );
}
