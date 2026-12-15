import { Disclosure, MetricGrid, MetricItem } from '@/shared/components';

import { configureGlanceSummary, type ConfigureGlanceCounts } from '../domain/configure-readings';
import styles from './journey-frame/journey-frame.module.scss';

/** Numeros reais da etapa atual do Configurar, sem inventar saude. */
export function ConfigureGlance({ counts }: { counts: ConfigureGlanceCounts }) {
  return (
    <div className={styles.glance}>
      <p className={styles.glanceStatus} role="status">
        {configureGlanceSummary(counts)}
      </p>
      <MetricGrid aria-label="Resumo da etapa atual" density="compact">
        {counts.step === 'project' ? (
          <>
            <MetricItem
              label="Inventário"
              value={counts.inventory === null ? 'Sem dado' : counts.inventory}
              hint={counts.warnings === null ? undefined : `${counts.warnings} avisos`}
            />
            <MetricItem
              label="Git"
              value={counts.gitChanges === null ? 'Sem dado' : counts.gitChanges}
              hint="Alteracoes locais nao commitadas"
            />
            {counts.components !== null ? (
              <MetricItem
                label="Componentes"
                value={counts.components}
                hint={counts.modified ? `${counts.modified} modificados a mao` : 'No harness aplicado'}
              />
            ) : null}
          </>
        ) : null}
        {counts.step === 'model' ? (
          <>
            <MetricItem label="Ambientes" value={counts.environments} />
            <MetricItem
              label="Plano"
              value={counts.planFiles === null ? 'Ainda nao' : `${counts.planFiles} arquivos`}
            />
          </>
        ) : null}
        {counts.step === 'review' ? (
          <>
            <MetricItem
              label="Arquivos"
              value={counts.planFiles === null ? 'Sem dado' : counts.planFiles}
              hint="Sem preserve"
            />
            <MetricItem label="Comandos" value={counts.planCommands === null ? 'Sem dado' : counts.planCommands} />
            <MetricItem label="Aprovados" value={counts.approvals === null ? 'Sem dado' : counts.approvals} />
          </>
        ) : null}
        {counts.step === 'run' ? (
          <MetricItem
            label="Passos"
            value={counts.runTotal === null ? 'Sem dado' : `${counts.runDone}/${counts.runTotal}`}
          />
        ) : null}
        {counts.step === 'result' ? (
          <MetricItem
            label="Validações"
            value={
              counts.validationTotal === null ? 'Sem dado' : `${counts.validationPassed}/${counts.validationTotal}`
            }
          />
        ) : null}
      </MetricGrid>
      <Disclosure summary="Como ler este resumo" className={styles.method}>
        <p className={styles.muted}>
          Os numeros mudam com a etapa. Inventario e git vem da descoberta; arquivos e comandos do plano (preserve nao
          conta); aprovados sao o que voce marcou na Revisao; passos e validacoes vem da execucao. &quot;Sem dado&quot;
          e leitura ausente, nao sucesso. O painel lateral repete o detalhe.
        </p>
      </Disclosure>
    </div>
  );
}
