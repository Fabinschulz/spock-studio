import { StatusChip } from '@/shared/components/ui';
import type { IntelligenceCarry, IntelligenceInspection } from '@/shared/schema';

import styles from './intelligence-summary.module.scss';

interface IntelligenceSummaryProps {
  /** O que o preparo levou para a branch da tarefa; vale depois de preparar. */
  carry?: IntelligenceCarry | null;
  /** O que o repositório já traz; vale antes de preparar e num clone novo. */
  inspection?: IntelligenceInspection | null;
}

const ACTION_LABEL: Record<string, string> = {
  carry: 'criado',
  update: 'atualizado',
  reused: 'já estava na base',
  kept: 'versão da equipe mantida',
  conflict: 'edição da equipe preservada',
  modified: 'editado à mão no projeto, não levado',
  blocked: 'bloqueado por segurança',
  excluded: 'local, fora do Git'
};

const ATTENTION_ACTIONS = new Set(['conflict', 'modified', 'blocked']);

/**
 * A inteligência do projeto (Harness, regras, MCP) em estados e números, com o detalhe numa lista que se abre. Não decide nada: o
 * motor já classificou cada arquivo; aqui só se mostra o que foi criado, atualizado, reaproveitado ou pede atenção.
 */
export function IntelligenceSummary({ carry, inspection }: IntelligenceSummaryProps) {
  if (carry && carry.state !== 'not_applied') return <CarrySummary carry={carry} />;
  if (inspection && inspection.state !== 'not_applied') return <InspectionSummary inspection={inspection} />;
  return null;
}

function CarrySummary({ carry }: { carry: IntelligenceCarry }) {
  const failed = carry.state === 'failed' || carry.state === 'uncommitted';
  const attention = carry.counts.attention;
  const shown = carry.items.filter((item) => item.action !== 'excluded');
  return (
    <section className={styles.root} aria-label="Inteligência do projeto" data-testid="intelligence-summary">
      <div className={styles.header}>
        <h3 className={styles.title}>Inteligência do projeto</h3>
        <StatusChip tone={failed || attention > 0 ? 'warning' : 'success'}>
          {failed ? 'Atenção' : carry.state === 'carried' ? 'Levada para a branch' : 'Já estava na base'}
        </StatusChip>
      </div>
      <p className={styles.hint}>{carry.message}</p>
      <ul className={styles.counts} aria-label="Resumo">
        <li title="Arquivos que não existiam na tarefa e foram criados">Criados: {carry.counts.created}</li>
        <li title="Arquivos de uma versão anterior do Spock, atualizados">Atualizados: {carry.counts.updated}</li>
        <li title="Já estavam iguais na base: nada foi regravado">Reaproveitados: {carry.counts.reused}</li>
        <li title="Editados à mão ou bloqueados: o Spock não os alterou">Precisam de atenção: {attention}</li>
      </ul>
      {shown.length > 0 ? (
        <details className={styles.details}>
          <summary>Ver os arquivos</summary>
          <ul>
            {shown.map((item) => (
              <li
                key={`${item.path}:${item.component}`}
                className={ATTENTION_ACTIONS.has(item.action) ? styles.attention : undefined}
              >
                <code>{item.path}</code>: {ACTION_LABEL[item.action] ?? item.action}
                {item.reason ? ` (${item.reason})` : ''}
              </li>
            ))}
          </ul>
        </details>
      ) : null}
      {carry.commit ? (
        <p className={styles.hint}>
          Vai no PR como um commit à parte ({carry.commit.slice(0, 10)}), separado do código da tarefa.
        </p>
      ) : null}
      <LocalSetup steps={carry.localSetup} />
    </section>
  );
}

function InspectionSummary({ inspection }: { inspection: IntelligenceInspection }) {
  const attention = inspection.state === 'attention';
  return (
    <section className={styles.root} aria-label="Inteligência do projeto" data-testid="intelligence-summary">
      <div className={styles.header}>
        <h3 className={styles.title}>Inteligência do projeto</h3>
        <StatusChip tone={attention ? 'warning' : 'success'}>
          {attention ? 'Precisa de atenção' : 'Recuperada do repositório'}
        </StatusChip>
      </div>
      <ul className={styles.counts} aria-label="Resumo">
        {inspection.assets.map((asset) => (
          <li key={asset.category} title={`${asset.intact} de ${asset.total} arquivos estão como o Spock os gravou`}>
            {asset.label}: {asset.intact}/{asset.total}
          </li>
        ))}
      </ul>
      {inspection.attention.length > 0 ? (
        <details className={styles.details} open>
          <summary>O que revisar</summary>
          <ul>
            {inspection.attention.map((line) => (
              <li key={line} className={styles.attention}>
                {line}
              </li>
            ))}
          </ul>
        </details>
      ) : null}
      <LocalSetup steps={inspection.pending} />
    </section>
  );
}

function LocalSetup({ steps }: { steps: string[] }) {
  if (steps.length === 0) return null;
  return (
    <details className={styles.details}>
      <summary>Falta configurar nesta máquina</summary>
      <ul>
        {steps.map((step) => (
          <li key={step}>{step}</li>
        ))}
      </ul>
    </details>
  );
}
