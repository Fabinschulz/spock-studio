import {
  ActiveFilters,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  PageSection,
  type ActiveFilter
} from '@/shared/components';
import type { ReviewFinding, ReviewView } from '@/shared/schema';
import { cn, plural } from '@/shared/utils';

import { applyFilter, hasFilter, NO_FILTER, type FindingFilter } from '../domain/finding-filter';
import { blocksByProjectRule, findingMode } from '../domain/finding-mode';
import { categoryCounts, categoryLabel, severityCounts } from '../domain/review-metrics';
import styles from '../review-dashboard.module.scss';
import { SECTION } from '../reveal-section';
import { FindingList, SEVERITY, type DecideFinding } from './finding-list';

/**
 * Os achados e recomendações, com filtro por gravidade, categoria e dimensão. Os quatro grupos continuam os de sempre: o que o
 * motor provou, o que o projeto declarou bloqueante, o que pede conferência e o que só recomenda. Filtrar esconde, nunca apaga.
 */
export function RecommendationsCenter({
  view,
  busy,
  filter,
  onFilter,
  onDecide
}: {
  view: ReviewView;
  busy: boolean;
  filter: FindingFilter;
  onFilter: (next: FindingFilter) => void;
  onDecide: DecideFinding;
}) {
  const { review, decisions } = view;
  const shown = applyFilter(review.findings, filter);
  const filtered = hasFilter(filter);

  // O modo vem do motor (ou da regra de sempre, nas revisões antigas): só informa, pede conferência ou bloqueia.
  const graded = shown.filter((f) => findingMode(f) !== 'informative');
  const confirmed = graded.filter((f) => f.confidence === 'confirmed');
  const byProject = graded.filter((f) => blocksByProjectRule(f) && f.confidence !== 'confirmed');
  const toCheck = graded.filter((f) => f.confidence !== 'confirmed' && !blocksByProjectRule(f));
  const recommendations = shown.filter((f) => findingMode(f) === 'informative');

  const list = (findings: ReviewFinding[], empty: string) => (
    <FindingList
      findings={findings}
      decisions={decisions}
      empty={filtered ? 'Nenhum achado com este filtro.' : empty}
      onDecide={onDecide}
      disabled={busy}
    />
  );

  const severities = severityCounts(review.findings).filter((item) => item.count > 0);
  const categories = categoryCounts(review.findings);
  const active: ActiveFilter[] = [
    ...(filter.severity
      ? [
          {
            key: 'severity',
            label: `Gravidade: ${SEVERITY[filter.severity].label}`,
            onRemove: () => onFilter({ ...filter, severity: null })
          }
        ]
      : []),
    ...(filter.category
      ? [
          {
            key: 'category',
            label: `Categoria: ${categoryLabel(filter.category)}`,
            onRemove: () => onFilter({ ...filter, category: null })
          }
        ]
      : []),
    ...(filter.dimension
      ? [
          {
            key: 'dimension',
            label: `Dimensão: ${filter.dimension.name}`,
            onRemove: () => onFilter({ ...filter, dimension: null })
          }
        ]
      : [])
  ];

  return (
    <div id={SECTION.center} tabIndex={-1} className={cn(styles.anchor, styles.dashboard)}>
      <PageSection
        title="Achados e recomendações"
        description="Filtre por gravidade ou categoria. Filtrar só esconde: nenhum achado some do relatório."
      >
        {review.findings.length > 0 ? (
          <FilterToolbar
            count={`Mostrando ${shown.length} de ${plural(review.findings.length, 'achado', 'achados')}.`}
            footer={<ActiveFilters filters={active} onClear={() => onFilter(NO_FILTER)} />}
          >
            <FilterChipRow aria-label="Filtrar por gravidade">
              {severities.map((item) => (
                <FilterChip
                  key={item.severity}
                  label={SEVERITY[item.severity].label}
                  count={item.count}
                  selected={filter.severity === item.severity}
                  onClick={() =>
                    onFilter({ ...filter, severity: filter.severity === item.severity ? null : item.severity })
                  }
                />
              ))}
            </FilterChipRow>
            {categories.length > 1 ? (
              <FilterChipRow aria-label="Filtrar por categoria">
                {categories.map((item) => (
                  <FilterChip
                    key={item.category}
                    label={item.label}
                    count={item.count}
                    selected={filter.category === item.category}
                    onClick={() =>
                      onFilter({ ...filter, category: filter.category === item.category ? null : item.category })
                    }
                  />
                ))}
              </FilterChipRow>
            ) : null}
          </FilterToolbar>
        ) : (
          <p className={styles.note}>Esta revisão não encontrou nada.</p>
        )}
      </PageSection>

      <PageSection
        title="Problemas confirmados"
        description="O padrão encontrado já é o defeito, e a linha está no que foi alterado."
      >
        {list(confirmed, 'Nenhum problema confirmado.')}
      </PageSection>
      {byProject.length > 0 ? (
        <PageSection
          title="Bloqueiam por regra do projeto"
          description="O Spock não provou o defeito: o projeto declarou em rules: que esta regra bloqueia. Corrija, descarte dizendo por que não vale, ou aceite o risco."
        >
          {list(byProject, 'Nenhum.')}
        </PageSection>
      ) : null}
      <PageSection
        title="A conferir"
        description="O Spock achou o padrão, mas só uma pessoa sabe se é defeito naquele contexto. Não bloqueiam a entrega."
      >
        {list(toCheck, 'Nada para conferir.')}
      </PageSection>
      <div id={SECTION.recommendations} tabIndex={-1} className={styles.anchor}>
        <PageSection title="Recomendações">{list(recommendations, 'Nenhuma recomendação.')}</PageSection>
      </div>
    </div>
  );
}
