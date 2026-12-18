import type { EngineClient } from '@/shared/api';
import { ErrorState, InlineNotice } from '@/shared/components/ui';
import { useAction } from '@/shared/hooks';
import type { CriticalAnalysis } from '@/shared/schema/delivery-decision';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { analyzeDelivery, decide, type DecisionInput } from '../service/delivery-decision-api';
import { AnalysisView } from './analysis-view';
import { DecisionForm } from './decision-form';
import styles from './delivery-decision-panel.module.scss';

interface DeliveryEndActionsProps {
  client: EngineClient;
  projectId: string;
  taskId: string;
  /** O limite de iterações já foi atingido: pedir alterações só segue subindo o limite, de propósito. */
  exhausted: boolean;
  maxIterations: number;
  /** Avisa quem mostra o ciclo que uma decisão foi registrada: o estado da tarefa precisa ser relido. */
  onChanged: () => void;
}

const noop = () => undefined;

type Mode = 'idle' | 'analysis' | 'request_changes';

/**
 * As duas ações da pessoa no fim de uma entrega, dentro do cartão da Home. "Nova análise" só lê e calcula (`pipeline.decision.analyze`: regra escrita, sem modelo,
 * nada gravado). "Pedir alterações" abre o formulário com a análise à vista e só registra no envio, depois do motivo, do problema e do resultado esperado.
 * Nenhuma das duas aprova o pull request nem faz o merge: isso é do provedor.
 */
export function DeliveryEndActions({
  client,
  projectId,
  taskId,
  exhausted,
  maxIterations,
  onChanged
}: DeliveryEndActionsProps) {
  const [mode, setMode] = useState<Mode>('idle');
  const [analysis, setAnalysis] = useState<CriticalAnalysis | null>(null);
  // Analisar só lê: não há por que reler o ciclo. Só a decisão registrada avisa quem mostra o ciclo.
  const reading = useAction(noop);
  const deciding = useAction(onChanged);
  const busy = reading.busy || deciding.busy;
  const error = deciding.error ?? reading.error;
  const { notice } = deciding;

  const analyze = (next: Exclude<Mode, 'idle'>) => {
    setMode(next);
    setAnalysis(null);
    void reading.run(() => analyzeDelivery(client, projectId, taskId), 'Não consegui analisar a entrega agora.', {
      success: (result) => {
        setAnalysis(result);
        return null;
      }
    });
  };

  const close = () => {
    setMode('idle');
    setAnalysis(null);
  };

  const submit = async (input: DecisionInput) => {
    const done = await deciding.run(
      () => decide(client, projectId, taskId, input),
      'Não consegui registrar a decisão.',
      {
        success: (result) =>
          result.created
            ? 'Alterações pedidas. Os passos afetados foram reabertos.'
            : 'Esta decisão já estava registrada: nada foi repetido.'
      }
    );
    if (done) close();
  };

  return (
    <div className={styles.section}>
      {mode === 'idle' ? (
        <div className={styles.actions}>
          <Button variant="outlined" disabled={busy} onClick={() => analyze('analysis')}>
            Nova análise
          </Button>
          <Button variant="contained" disabled={busy} onClick={() => analyze('request_changes')}>
            Pedir alterações
          </Button>
        </div>
      ) : null}
      {mode === 'idle' ? (
        <p className={styles.muted}>
          A nova análise só lê os registros de agora e calcula onde a entrega diverge do que foi avaliado: não roda
          testes nem juízes e não grava nada. Pedir alterações registra a sua decisão e reabre só os passos afetados.
          Aprovar o pull request e fazer o merge ficam no provedor, com a confirmação de lá.
        </p>
      ) : null}

      {mode === 'analysis' ? (
        <section className={styles.section} aria-label="Nova análise da entrega">
          <h4 className={styles.subtitle}>Nova análise da entrega</h4>
          {analysis ? (
            <>
              <InlineNotice tone="info">
                Calculada agora, só lendo os registros. Nada foi gravado nem reaberto.
              </InlineNotice>
              <AnalysisView analysis={analysis} />
            </>
          ) : null}
          <div className={styles.actions}>
            <Button variant="outlined" disabled={busy} onClick={close}>
              Fechar a análise
            </Button>
            <Button variant="contained" disabled={busy} onClick={() => analyze('request_changes')}>
              Pedir alterações
            </Button>
          </div>
        </section>
      ) : null}

      {mode === 'request_changes' ? (
        <DecisionForm
          kind="request_changes"
          analysis={analysis}
          exhausted={exhausted}
          maxIterations={maxIterations}
          busy={busy}
          onSubmit={(input) => void submit(input)}
          onCancel={close}
        />
      ) : null}

      {error ? <ErrorState>{error}</ErrorState> : null}
      {notice ? (
        <InlineNotice tone="success" role="status">
          {notice.text}
        </InlineNotice>
      ) : null}
    </div>
  );
}
