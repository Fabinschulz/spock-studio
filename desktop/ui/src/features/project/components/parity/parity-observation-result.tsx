import { shortHash } from '@/features/quality-assessment';
import { InlineNotice, StatusBadge } from '@/shared/components';
import type { ModernizationPair, ParityObservation } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { SUPPORT_ICON } from '../modernization/modernization-labels';
import shared from '../modernization/modernization.module.scss';
import { NO_DATA, screenWording, sideLabel } from '../../domain/parity';
import { OBSERVED_SIDES, OUTCOME, noDataReason, sideResult, totalsText } from '../../domain/parity-observation';
import styles from './parity.module.scss';

interface ParityObservationResultProps {
  pair: ModernizationPair;
  observation: ParityObservation;
  /** Falso quando o arquivo de cenários mudou depois desta observação. */
  current: boolean;
}

/**
 * A observação que vale para o par: o que cada cenário deu em cada lado e o desfecho da comparação. Contagens, nunca
 * percentual, e os pontos cegos do motor sempre à vista: cenário verde nos dois lados não é a funcionalidade inteira.
 */
export function ParityObservationResult({ pair, observation, current }: ParityObservationResultProps) {
  const running = observation.state === 'running';

  return (
    <div className={shared.stack}>
      <div className={styles.resultHead}>
        <StatusBadge tone={running ? 'info' : 'neutral'} icon={SUPPORT_ICON[running ? 'info' : 'neutral']}>
          {running ? 'Executando nos dois lados' : 'Execução terminada'}
        </StatusBadge>
        <p className={shared.path}>
          Pedida <time dateTime={observation.requestedAt}>{formatEngineDate(observation.requestedAt)}</time>, com os
          cenários de impressão <span className={shared.mono}>{shortHash(observation.scenariosHash)}</span>
        </p>
      </div>

      {running ? (
        <InlineNotice tone="info">
          A leitura se refaz sozinha a cada poucos segundos. Logo depois do pedido um lado pode aparecer como executando
          sem resultado nenhum ainda: o primeiro registro da execução só é gravado quando ela começa a rodar.
        </InlineNotice>
      ) : null}
      {current ? null : (
        <InlineNotice tone="warning">
          Os cenários gravados mudaram depois desta observação: o resultado abaixo é dos cenários antigos. Mande
          executar de novo para observar os atuais.
        </InlineNotice>
      )}

      <dl className={shared.facts}>
        {OBSERVED_SIDES.map((side) => (
          <div key={side}>
            <dt>{`Execução no ${sideLabel(side)}`}</dt>
            <dd>
              {pair[side].displayName}, avaliação <span className={shared.mono}>{observation[side].assessmentId}</span>
              {observation[side].dataPlanHash ? (
                <>
                  , dados de teste aprovados (impressão{' '}
                  <span className={shared.mono}>{shortHash(observation[side].dataPlanHash)}</span>)
                </>
              ) : (
                ', sem plano de dados de teste'
              )}
            </dd>
          </div>
        ))}
      </dl>

      <div className={shared.tableWrap}>
        <table className={shared.table}>
          <caption className="visually-hidden">Desfecho de cada cenário nos dois lados</caption>
          <thead>
            <tr>
              <th scope="col">Cenário</th>
              <th scope="col">Legado</th>
              <th scope="col">Moderno</th>
              <th scope="col">Desfecho</th>
            </tr>
          </thead>
          <tbody>
            {observation.scenarios.map((scenario) => {
              const outcome = OUTCOME[scenario.outcome];
              const reason = noDataReason(scenario.reason);
              return (
                <tr key={scenario.id}>
                  <th scope="row">{scenario.title}</th>
                  {OBSERVED_SIDES.map((side) => {
                    const result = sideResult(scenario[side]);
                    return (
                      <td key={side} data-label={side === 'legacy' ? 'Legado' : 'Moderno'}>
                        <StatusBadge tone={result.tone} icon={SUPPORT_ICON[result.tone]} variant="label">
                          {result.label}
                        </StatusBadge>
                      </td>
                    );
                  })}
                  <td data-label="Desfecho">
                    {running && scenario.outcome === 'no_data' ? (
                      <span className={styles.qualifier}>Aguardando as duas execuções</span>
                    ) : (
                      <>
                        <StatusBadge tone={outcome.tone} icon={SUPPORT_ICON[outcome.tone]} variant="label">
                          {outcome.label}
                        </StatusBadge>
                        {reason ? <p className={shared.lead}>{reason}</p> : null}
                      </>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {running ? null : (
        <p className={shared.lead}>
          {observation.scenarios.length === 0 ? NO_DATA : `${totalsText(observation.totals)}.`}
          {observation.totals.noData > 0
            ? ' Sem dado não conta a favor nem contra: o cenário não chegou a comparar os dois lados.'
            : null}
        </p>
      )}

      <div className={styles.evidence}>
        <p className={styles.evidenceTitle}>O que esta observação não vê</p>
        <ul className={shared.plainList} aria-label="O que esta observação não vê">
          {observation.blindSpots.map((spot) => (
            <li key={`${spot.kind}:${spot.where ?? ''}`} className={shared.lead}>
              {screenWording(spot.detail)}
            </li>
          ))}
        </ul>
      </div>
    </div>
  );
}
