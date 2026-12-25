import type { EngineClient } from '@/shared/api';
import { AppIcon, EmptyPanel, InlineNotice, RefreshButton, ResourceView } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { ModernizationPair } from '@/shared/schema';
import { useCallback } from 'react';

import shared from '../modernization/modernization.module.scss';
import { screenWording } from '../../domain/parity';
import { useParityObservation, useParityScenarios } from '../../hooks/use-parity-observation';
import { observeParity, type ParityObserveRequest } from '../../service/project-api';
import { ParityObserveForm } from './parity-observation-request';
import { ParityObservationResult } from './parity-observation-result';
import { ParityScenarioList } from './parity-observation-scenarios';
import styles from './parity.module.scss';

interface ParityObservationPanelProps {
  client: EngineClient;
  pair: ModernizationPair;
  /** As duas execuções terminaram: os estados de paridade leem os fatos da observação e precisam ser lidos de novo. */
  onObserved: () => void;
}

/**
 * O comportamento observado de um par: os cenários que o agente gravou, o pedido de execução nos dois lados e o desfecho de
 * cada cenário. Só a pessoa manda executar, e a tela nunca escreve o resultado: ele é lido das execuções gravadas.
 */
export function ParityObservationPanel({ client, pair, onObserved }: ParityObservationPanelProps) {
  const scenarios = useParityScenarios(client, pair.id);
  const observation = useParityObservation(client, pair.id, onObserved);
  const reloadObservation = observation.reload;
  const action = useAction(reloadObservation);
  const running = observation.status === 'ready' && observation.value.observation?.state === 'running';

  const reloadScenarios = scenarios.reload;
  const reload = useCallback(() => {
    reloadScenarios();
    reloadObservation();
  }, [reloadScenarios, reloadObservation]);

  const observe = (request: ParityObserveRequest) =>
    void action.run(() => observeParity(client, pair.id, request), 'Não foi possível pedir a execução dos cenários.', {
      success: () => 'Execução pedida nos dois lados. O resultado aparece abaixo conforme cada lado termina.'
    });

  return (
    <section className={shared.group} aria-label="Comportamento observado">
      <div className={shared.groupHead}>
        <h3 className={shared.groupTitle}>Comportamento observado</h3>
        <RefreshButton label="Ler os cenários de novo" onClick={reload} />
      </div>
      <p className={shared.lead}>
        Os mesmos cenários rodam no legado e no moderno, cada um na avaliação do sistema do seu projeto. Cenário que
        passa nos dois lados concorda; que passa num e falha no outro diverge; o resto é Sem dado. Só você manda
        executar.
      </p>

      <ResourceView
        resource={scenarios}
        loading="Lendo os cenários do par…"
        fallbackError="Não foi possível ler os cenários do par."
      >
        {(review) =>
          review ? (
            <div className={shared.stack}>
              <ParityScenarioList review={review} />
              {review.valid ? (
                <section className={shared.stack} aria-label="Executar os cenários">
                  <h4 className={styles.subTitle}>Executar os cenários</h4>
                  <ParityObserveForm
                    client={client}
                    pair={pair}
                    review={review}
                    running={running}
                    busy={action.busy}
                    onObserve={observe}
                  />
                </section>
              ) : null}
            </div>
          ) : (
            <EmptyPanel
              compact
              icon={<AppIcon name="info" size="inherit" />}
              title="O projeto moderno ainda não tem cenários de comportamento"
            >
              Peça ao seu agente, com o MCP do Spock, para preparar os cenários do par: ele grava o arquivo no projeto
              moderno e confere. Sem cenários nada é observado, e isso não diz nada sobre o comportamento.
            </EmptyPanel>
          )
        }
      </ResourceView>

      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {action.error ? <InlineNotice tone="danger">{screenWording(action.error)}</InlineNotice> : null}

      <h4 className={styles.subTitle}>Resultado da última execução</h4>
      <ResourceView
        resource={observation}
        loading="Lendo a observação do par…"
        fallbackError="Não foi possível ler a observação do par."
      >
        {(value) =>
          value.observation ? (
            <ParityObservationResult pair={pair} observation={value.observation} current={value.current !== false} />
          ) : (
            <p className={shared.lead}>
              Nenhuma execução foi pedida para este par ainda: nenhum cenário foi observado.
            </p>
          )
        }
      </ResourceView>
    </section>
  );
}
