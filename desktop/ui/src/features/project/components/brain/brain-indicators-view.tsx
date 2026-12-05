import { formatEngineDate } from '@/shared/utils';
import { FileIcon, LayersIcon, SeverityWarningIcon, ShareIcon, TimeOClockIcon } from '@mariliz/ui-kit';
import type { ComponentType, ReactNode } from 'react';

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
}

/**
 * Cinco números, cada um com a definição no próprio texto e o dado de onde vem, e as lacunas que o Spock declara. Nenhum
 * percentual de "inteligência": quando o motor não trouxe a leitura, o campo diz "sem dados". Alerta que tem para onde ir vira
 * botão: filtra o mapa ou abre a área que resolve.
 */
export function BrainIndicatorsView({ indicators, onShowOutdated, onShowGaps, onOpenArea }: ViewProps) {
  const { coverage, freshness, relations, domains, gaps, analysis } = indicators;
  const stale = freshness ? freshness.outdated + freshness.pending : 0;
  return (
    <>
      <ul className={styles.indicators} aria-label="Indicadores do conhecimento">
        <Indicator
          icon={FileIcon}
          label="Cobertura do índice"
          value={coverage ? `${number(coverage.indexed)} de ${number(coverage.allowed)}` : 'Sem dados'}
          hint="Dos arquivos que a IA pode ler, quantos estão no índice."
        />
        <Indicator
          icon={SeverityWarningIcon}
          tone={stale > 0 ? 'warning' : undefined}
          label="Desatualizados e pendentes"
          value={freshness ? `${number(freshness.outdated)} e ${number(freshness.pending)}` : 'Sem dados'}
          hint="Arquivos que mudaram depois de indexados e os que ainda não entraram."
          action={
            freshness && freshness.outdated > 0 ? (
              <button type="button" className={styles.link} onClick={onShowOutdated}>
                Ver só desatualizados
              </button>
            ) : null
          }
        />
        <Indicator
          icon={ShareIcon}
          label="Relações mapeadas"
          value={relations ? number(relations.total) : 'Sem dados'}
          hint={
            relations
              ? `${number(relations.imports)} importam · ${number(relations.uses)} usam · ${number(relations.tests)} testes. Só as que um detector provou.`
              : 'O mapa não foi lido.'
          }
        />
        <Indicator
          icon={LayersIcon}
          label="Domínios identificados"
          value={String(domains.length)}
          hint={domains.map((domain) => CATEGORY_PLURAL[domain]).join(', ')}
        />
        <Indicator
          icon={TimeOClockIcon}
          label="Última leitura"
          value={analysis.indexRefreshedAt ? formatEngineDate(analysis.indexRefreshedAt) : 'Sem dados'}
          hint={
            analysis.historyReadAt
              ? `Histórico do git lido em ${formatEngineDate(analysis.historyReadAt)}.`
              : 'O histórico do git ainda não foi lido por esta máquina.'
          }
        />
      </ul>
      {gaps.length > 0 ? (
        <div className={styles.gapBlock}>
          <p className={styles.gapHead}>
            <span className={styles.indicatorLabel}>
              {count(gaps.length, 'lacuna declarada', 'lacunas declaradas')}
            </span>
            <button type="button" className={styles.link} onClick={onShowGaps}>
              Ver no mapa só o que tem lacuna
            </button>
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
                      <button type="button" className={styles.link} onClick={() => onOpenArea(target.area)}>
                        {target.label}
                      </button>
                    </>
                  ) : null}
                </li>
              );
            })}
          </ul>
        </div>
      ) : null}
    </>
  );
}

interface IndicatorProps {
  icon: ComponentType<{ fontSize?: 'inherit' | 'small'; 'aria-hidden'?: boolean }>;
  label: string;
  value: string;
  hint: string;
  tone?: 'warning';
  action?: ReactNode;
}

function Indicator({ icon: Icon, label, value, hint, tone, action }: IndicatorProps) {
  return (
    <li className={styles.indicator} data-tone={tone}>
      <p className={styles.indicatorLabel}>
        <Icon fontSize="inherit" aria-hidden />
        {label}
      </p>
      <p className={styles.indicatorValue}>{value}</p>
      <p className={styles.indicatorHint}>{hint}</p>
      {action}
    </li>
  );
}
