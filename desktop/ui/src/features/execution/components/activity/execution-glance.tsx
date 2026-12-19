import { Disclosure, MetricGrid, MetricItem } from '@/shared/components';

import {
  evidenceHint,
  executionGlanceSummary,
  modelHint,
  stagesHint,
  timelineHint,
  type ExecutionGlanceCounts
} from '../../domain/execution-readings';
import styles from './execution-glance.module.scss';

/** Numeros reais da execucao num olhar: etapas, linha do tempo, evidencias e modelo, sem inventar saude. */
export function ExecutionGlance({ counts }: { counts: ExecutionGlanceCounts }) {
  return (
    <div className={styles.glance}>
      <p className={styles.glanceStatus} role="status">
        {executionGlanceSummary(counts)}
      </p>
      <MetricGrid aria-label="Resumo da execução" density="compact">
        <MetricItem label="Etapas" value={counts.stages} hint={stagesHint(counts.stages)} />
        <MetricItem label="Linha do tempo" value={counts.timeline} hint={timelineHint(counts.timeline)} />
        <MetricItem label="Evidências" value={counts.evidence} hint={evidenceHint(counts.evidence)} />
        <MetricItem
          label="Modelo"
          value={counts.modelCalls === null ? 'Sem dados' : counts.modelCalls}
          hint={modelHint(counts.modelCalls, counts.tokens)}
        />
      </MetricGrid>
      <Disclosure summary="Como ler este resumo" className={styles.method}>
        <dl className={styles.readings}>
          <div>
            <dt>Etapas</dt>
            <dd>Fases do acompanhamento com eventos (ledger). Zero significa que ainda nao houve etapa registrada.</dd>
          </div>
          <div>
            <dt>Linha do tempo</dt>
            <dd>Eventos narrados pelo motor nesta execucao. Nao e progresso percentual.</dd>
          </div>
          <div>
            <dt>Evidências</dt>
            <dd>Trechos e arquivos ligados ao resultado. Lista vazia nao prova ausencia de trabalho fora do Spock.</dd>
          </div>
          <div>
            <dt>Modelo</dt>
            <dd>
              Chamadas e tokens so aparecem quando o motor contou uso. &quot;Sem dados&quot; nao e zero chamadas: e
              contagem ausente.
            </dd>
          </div>
        </dl>
      </Disclosure>
    </div>
  );
}
