import { StatusChip } from '@/shared/components/ui';
import { formatEngineDate } from '@/shared/utils';
import { Tooltip } from '@mariliz/ui-kit';

import type { Indicator } from '../../domain/delivery-result-types';
import { ORIGIN_LABEL, ORIGIN_MEANING, ORIGIN_TONE } from '../../domain/labels';
import styles from './delivery-result.module.scss';

/**
 * Uma leitura do resultado: o nome (com a dica do que ela significa e do limite dela, alcançável por Tab), o valor e o selo de origem.
 * O valor só ganha cor quando o Spock o viu; declarado ou sem dado nunca fica verde.
 */
export function DeliveryResultIndicator({ indicator }: { indicator: Indicator }) {
  return (
    <li className={styles.indicator}>
      <div className={styles.indicatorHead}>
        <Tooltip title={`${indicator.help} Origem: ${ORIGIN_MEANING[indicator.origin]}`}>
          <button type="button" className={styles.term}>
            {indicator.label}
          </button>
        </Tooltip>
        <span className={styles.seal} data-verdict>
          <StatusChip tone={ORIGIN_TONE[indicator.origin]}>{ORIGIN_LABEL[indicator.origin]}</StatusChip>
        </span>
      </div>
      {/* "Sem dado", "Não executado" e "Não se aplica" já estão no selo: repetir o valor só poluiria a linha. */}
      {indicator.value === ORIGIN_LABEL[indicator.origin] ? null : (
        <p className={`${styles.value} ${styles[indicator.tone]}`}>{indicator.value}</p>
      )}
      {indicator.seenAt ? <p className={styles.seenAt}>Registrado {formatEngineDate(indicator.seenAt)}</p> : null}
      {indicator.note ? <p className={styles.note}>{indicator.note}</p> : null}
    </li>
  );
}
