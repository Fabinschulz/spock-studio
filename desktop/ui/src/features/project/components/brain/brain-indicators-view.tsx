import {
  CollapsibleSection,
  LinkButton,
  MetricGrid,
  MetricItem
} from '@/shared/components';
import { formatEngineDate } from '@/shared/utils';
import { FileIcon, SeverityWarningIcon, ShareIcon } from '@mariliz/ui-kit';

import type { BrainIndicators } from '../../domain/brain/brain-indicators';
import { CATEGORY_PLURAL } from '../../domain/brain/brain-text';
import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import { count } from '../../domain/knowledge-text';
import styles from './brain.module.scss';

const number = (value: number) => value.toLocaleString('pt-BR');

/** Para onde cada lacuna declarada leva quando há uma tela que resolve; as demais são só aviso. */
const GAP_AREA: Partial<Record<string, { area: KnowledgeAreaId; label: string }>> = {
  'unauthorized-sources': { area: 'external', label: 'Abrir Fontes externas' },
  candidates: { area: 'approved', label: 'Abrir Conhecimento aprovado' },
  'broken-anchors': { area: 'approved', label: 'Abrir Conhecimento aprovado' }
};

interface ViewProps {
  indicators: BrainIndicators;
  /** Aplica "só desatualizados" no mapa. */
  onShowOutdated: () => void;
  /** Aplica "só com lacuna" no mapa. */
  onShowGaps: () => void;
  onOpenArea: (area: KnowledgeAreaId) => void;
  /** O filtro de desatualizados está ligado: a métrica fica marcada. */
  outdatedSelected?: boolean;
}

/**
 * Três números decisivos — cobertura, frescor e relações — e o resto no meta ou recolhido. Domínios e última leitura
 * não decidem o próximo passo, então ficam fora da grade. Lacunas começam fechadas, com a contagem no título.
 */
export function BrainIndicatorsView({
  indicators,
  onShowOutdated,
  onShowGaps,
  onOpenArea,
  outdatedSelected = false
}: ViewProps) {
  const { coverage, freshness, relations, domains, gaps, analysis } = indicators;
  const stale = freshness ? freshness.outdated + freshness.pending : 0;
  const domainText =
    domains.length > 0 ? domains.map((domain) => CATEGORY_PLURAL[domain]).join(', ') : 'nenhum domínio no mapa';
  const lastRead = analysis.indexRefreshedAt
    ? formatEngineDate(analysis.indexRefreshedAt)
    : 'ainda sem leitura nesta máquina';
  const historyHint = analysis.historyReadAt
    ? `Histórico do git lido em ${formatEngineDate(analysis.historyReadAt)}.`
    : 'O histórico do git ainda não foi lido por esta máquina.';

  return (
    <div className={styles.indicatorsBlock}>
      <MetricGrid aria-label="Indicadores do conhecimento" density="compact">
        <MetricItem
          icon={<FileIcon fontSize="inherit" aria-hidden />}
          label="Cobertura do índice"
          value={coverage ? `${number(coverage.indexed)} de ${number(coverage.allowed)}` : 'Sem dados'}
          hint="Dos arquivos que a IA pode ler, quantos estão no índice."
        />
        <MetricItem
          icon={<SeverityWarningIcon fontSize="inherit" aria-hidden />}
          tone={stale > 0 ? 'warning' : 'neutral'}
          label="Desatualizados e pendentes"
          value={freshness ? `${number(freshness.outdated)} e ${number(freshness.pending)}` : 'Sem dados'}
          hint="Arquivos que mudaram depois de indexados e os que ainda não entraram."
          onSelect={freshness && freshness.outdated > 0 ? onShowOutdated : undefined}
          selected={outdatedSelected}
          actionLabel="Ver só desatualizados"
        />
        <MetricItem
          icon={<ShareIcon fontSize="inherit" aria-hidden />}
          label="Relações mapeadas"
          value={relations ? number(relations.total) : 'Sem dados'}
          hint={
            relations
              ? `${number(relations.imports)} importam · ${number(relations.uses)} usam · ${number(relations.tests)} testes. Só as que um detector provou.`
              : 'O mapa não foi lido.'
          }
        />
      </MetricGrid>
      <p className={styles.indicatorsMeta}>
        {count(domains.length, 'domínio', 'domínios')}: {domainText}. Última leitura: {lastRead}. {historyHint}
      </p>
      {gaps.length > 0 ? (
        <CollapsibleSection
          title="Lacunas declaradas"
          count={gaps.length}
          countLabel={count(gaps.length, 'lacuna declarada', 'lacunas declaradas')}
          tone="warning"
        >
          <p className={styles.gapActions}>
            <LinkButton onClick={onShowGaps}>Ver no mapa só o que tem lacuna</LinkButton>
          </p>
          <ul className={styles.gaps}>
            {gaps.map((gap) => {
              const target = GAP_AREA[gap.code];
              return (
                <li key={gap.code}>
                  {gap.text}
                  {target ? (
                    <>
                      {' '}
                      <LinkButton onClick={() => onOpenArea(target.area)}>{target.label}</LinkButton>
                    </>
                  ) : null}
                </li>
              );
            })}
          </ul>
        </CollapsibleSection>
      ) : null}
    </div>
  );
}
