import { SurfaceCard } from '@/shared/components';
import { formatEngineDate } from '@/shared/utils';

import type { BrainIndicators } from '../../domain/brain/brain-indicators';
import { CATEGORY_PLURAL } from '../../domain/brain/brain-text';
import { count } from '../../domain/knowledge-text';
import styles from './brain.module.scss';

const number = (value: number) => value.toLocaleString('pt-BR');

/**
 * Seis números, cada um com a definição no próprio texto e o dado de onde vem. Nenhum percentual de "inteligência": quando o
 * motor não trouxe a leitura, o campo diz "sem dados".
 */
export function BrainIndicatorsView({ indicators }: { indicators: BrainIndicators }) {
  const { coverage, freshness, relations, domains, gaps, analysis } = indicators;
  return (
    <>
      <ul className={styles.indicators} aria-label="Indicadores do conhecimento">
        <Indicator
          label="Cobertura do índice"
          value={coverage ? `${number(coverage.indexed)} de ${number(coverage.allowed)}` : 'Sem dados'}
          hint="Dos arquivos que a IA pode ler, quantos estão no índice."
        />
        <Indicator
          label="Desatualizados e pendentes"
          value={freshness ? `${number(freshness.outdated)} e ${number(freshness.pending)}` : 'Sem dados'}
          hint="Arquivos que mudaram depois de indexados e os que ainda não entraram."
        />
        <Indicator
          label="Relações mapeadas"
          value={relations ? number(relations.total) : 'Sem dados'}
          hint={
            relations
              ? `${number(relations.imports)} importam · ${number(relations.uses)} usam · ${number(relations.tests)} testes. Só as que um detector provou.`
              : 'O mapa não foi lido.'
          }
        />
        <Indicator
          label="Domínios identificados"
          value={String(domains.length)}
          hint={domains.map((domain) => CATEGORY_PLURAL[domain]).join(', ')}
        />
        <Indicator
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
        <div>
          <p className={styles.indicatorLabel}>{count(gaps.length, 'lacuna declarada', 'lacunas declaradas')}</p>
          <ul className={styles.gaps}>
            {gaps.map((gap) => (
              <li key={gap.code}>{gap.text}</li>
            ))}
          </ul>
        </div>
      ) : null}
    </>
  );
}

function Indicator({ label, value, hint }: { label: string; value: string; hint: string }) {
  return (
    <li>
      <SurfaceCard className={styles.indicator}>
        <p className={styles.indicatorLabel}>{label}</p>
        <p className={styles.indicatorValue}>{value}</p>
        <p className={styles.indicatorHint}>{hint}</p>
      </SurfaceCard>
    </li>
  );
}
