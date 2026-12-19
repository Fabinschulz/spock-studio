import { AppIcon, InlineNotice, MetricGrid, MetricItem, StatusChip } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { CloudConnection, IacGeneratePlan } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import { LINKED_UNREADABLE } from '../../domain/linked-connections';
import type { GenerateFlow } from '../../hooks/use-generate-flow';
import { CostEstimateView } from './cost-estimate';
import styles from './generate.module.scss';
import { ReviewedChanges, SaveReviewedFiles } from '../reviewed-files';

interface GenerateReviewProps {
  flow: GenerateFlow;
  plan: IacGeneratePlan;
  /** A conexão vinculada da mesma nuvem do desenho. */
  connection: CloudConnection | null;
  linked: CloudConnection[] | null;
}

/** O diff dos arquivos, o que é cobrado e a gravação; com verificação falhando, só o que falhou e o caminho de volta. */
export function GenerateReview({ flow, plan, connection, linked }: GenerateReviewProps) {
  const { state, options, busy } = flow;
  const failed = plan.checks.filter((check) => !check.passed);
  const created = plan.changes.filter((change) => change.op === 'create').length;
  return (
    <section className={styles.review} aria-label="Revisar a infraestrutura gerada">
      {failed.length > 0 ? (
        <InlineNotice tone="warning" title="O desenho não passou nas verificações">
          <p className={styles.hint}>
            Nenhum arquivo foi montado. Volte ao desenho, corrija o que está abaixo e revise de novo: o que você digitou
            continua lá.
          </p>
          <ul className={styles.list} aria-label="Verificações que falharam">
            {failed.map((check) => (
              <li key={check.id}>
                {check.description}
                {check.detail ? ` (${check.detail})` : ''}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : (
        <>
          <div className={styles.resultHead}>
            <StatusChip tone="success">Passou em todas as verificações</StatusChip>
            <code className={styles.path}>{plan.root}</code>
          </div>
          <MetricGrid aria-label="Resumo do que será gravado" density="compact">
            <MetricItem label="Arquivos novos" value={created} />
            <MetricItem label="Arquivos alterados" value={plan.changes.length - created} />
            <MetricItem label="Itens cobrados" value={plan.costs.length} hint="O preço depende da região e do uso" />
          </MetricGrid>

          <div className={styles.group}>
            <h3 className={styles.groupTitle}>Arquivos que serão gravados</h3>
            <p className={styles.hint}>Confira o diff de cada arquivo. Só eles vão para o projeto.</p>
            <ReviewedChanges changes={plan.changes} />
          </div>

          <div className={styles.group}>
            <h3 className={styles.groupTitle}>O que é cobrado</h3>
            <ul className={styles.list} aria-label="O que é cobrado">
              {plan.costs.map((cost) => (
                <li key={cost.resource}>
                  <strong>{cost.resource}</strong>: {cost.billing}
                </li>
              ))}
            </ul>
            {!options.costEstimate ? null : state.estimate ? (
              <CostEstimateView estimate={state.estimate} />
            ) : connection ? (
              <div className={styles.actions}>
                <Button
                  type="button"
                  variant="outlined"
                  startIcon={<AppIcon name="estimate" size="sm" />}
                  disabled={busy}
                  onClick={() => void flow.estimate(connection)}
                >
                  {busy ? 'Estimando o custo…' : `Estimar o custo com os preços da ${options.label}`}
                </Button>
              </div>
            ) : linked === null ? (
              <p className={styles.hint}>{LINKED_UNREADABLE}</p>
            ) : (
              <>
                <p className={styles.hint}>
                  Para estimar o custo, vincule uma conexão {options.label} ao projeto e libere nela a leitura de preços
                  públicos.
                </p>
                <div className={styles.actions}>
                  <Button type="button" variant="outlined" size="small" href={pathTo('cloud')}>
                    Abrir Conexões › Nuvem
                  </Button>
                </div>
              </>
            )}
          </div>

          {plan.notes.length > 0 ? (
            <div className={styles.group}>
              <h3 className={styles.groupTitle}>Observações</h3>
              <ul className={styles.list} aria-label="Observações">
                {plan.notes.map((note) => (
                  <li key={note}>{note}</li>
                ))}
              </ul>
            </div>
          ) : null}
        </>
      )}
      {flow.error ? (
        <InlineNotice tone="danger" title="Não foi possível concluir">
          {flow.error}
        </InlineNotice>
      ) : null}
      <SaveReviewedFiles
        what="os arquivos de infraestrutura"
        busy={busy}
        canSave={failed.length === 0}
        onSave={() => void flow.save(plan.planId)}
        onBack={() => flow.dispatch({ type: 'back' })}
        backLabel="Voltar ao desenho"
      />
    </section>
  );
}
