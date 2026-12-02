import { PageSection, StatusChip } from '@/shared/components';
import type { GateResult, Review } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

import styles from '../quality-page.module.scss';

const GATE: Record<GateResult['state'], { tone: Tone; label: string }> = {
  passed: { tone: 'success', label: 'Passou' },
  failed: { tone: 'danger', label: 'Falhou' },
  blocked: { tone: 'warning', label: 'Bloqueada' },
  not_run: { tone: 'neutral', label: 'Não rodou' },
  timed_out: { tone: 'warning', label: 'Estourou o prazo' },
  cancelled: { tone: 'neutral', label: 'Cancelada' }
};

const REQUIREMENT = {
  met: 'Atendido',
  partial: 'Em parte',
  not_met: 'Não atendido',
  unknown: 'Sem evidência'
} as const;

/** O que a pessoa pediu além da revisão simples: o que o modelo viu, a conferência dos critérios e o resultado de cada verificação. */
export function ReviewExtras({ review }: { review: Review }) {
  const gates = review.gates ?? [];
  const requirements = review.requirements ?? [];
  const runs = review.modelRuns ?? [];
  const scan = review.dependencyScan ?? null;
  const origin = review.origin ?? null;
  return (
    <>
      {origin ? (
        <p className={styles.provenance} aria-label="Item de origem da revisão">
          Os critérios partiram do item <strong>{origin.key}</strong> · {origin.title} ({origin.type}), como o Spock o
          tinha sincronizado
          {origin.syncedAsOf ? ` até ${new Date(origin.syncedAsOf).toLocaleString('pt-BR')}` : ''}.
        </p>
      ) : null}
      {gates.length > 0 ? (
        <PageSection
          title="Verificações do projeto"
          description="Comandos que o projeto define, rodados com a sua autorização. Uma verificação que não rodou nunca conta como aprovada."
        >
          <ul className={styles.judges}>
            {gates.map((gate) => (
              <li key={gate.id} className={styles.judge}>
                <div className={styles.findingHead}>
                  <StatusChip tone={GATE[gate.state].tone}>{GATE[gate.state].label}</StatusChip>
                  <strong>{gate.command}</strong>
                  <span className={styles.rule}>{gate.origin}</span>
                </div>
                <p className={styles.advice}>{gate.summary}</p>
                {gate.logTail ? (
                  <pre className={styles.excerpt} aria-label={`Saída de ${gate.command}`}>
                    {gate.logTail}
                  </pre>
                ) : null}
              </li>
            ))}
          </ul>
        </PageSection>
      ) : null}

      {scan ? (
        <PageSection
          title="Vulnerabilidades das dependências"
          description="Consulta pedida por você. O que sai é só a lista de pacotes e versões alterados, sem caminhos, nome do projeto nem código."
        >
          <p className={styles.note} role="status">
            {scan.state === 'used'
              ? `${scan.packages} pacote(s) com versão consultados em ${scan.source}: ${scan.affected} com vulnerabilidade conhecida (${scan.advisories} aviso(s)).${scan.truncated ? ' Só os primeiros foram consultados.' : ''}`
              : scan.state === 'nothing'
                ? 'A alteração não acrescentou nem mudou dependência com versão que o Spock leia: nada foi enviado.'
                : scan.state === 'failed'
                  ? `A consulta a ${scan.source} não respondeu (${scan.failureCode ?? 'erro'}). Ela não rodou, e isso não é aprovação.`
                  : 'Nenhuma fonte de vulnerabilidades está disponível nesta instalação: a consulta não rodou.'}
          </p>
        </PageSection>
      ) : null}

      {requirements.length > 0 ? (
        <PageSection
          title="Critérios de aceite"
          description="Conferência feita por modelo. Um critério só conta como atendido com a linha do diff que o atende."
        >
          <ul className={styles.judges}>
            {requirements.map((check) => (
              <li key={check.index} className={styles.judge}>
                <div className={styles.findingHead}>
                  <StatusChip
                    tone={check.status === 'met' ? 'success' : check.status === 'unknown' ? 'neutral' : 'warning'}
                  >
                    {REQUIREMENT[check.status]}
                  </StatusChip>
                  <strong>{`${check.index}. ${check.text}`}</strong>
                </div>
                {check.path ? (
                  <span className={styles.path}>
                    {check.path}
                    {check.line === null ? '' : `, linha ${check.line}`}
                  </span>
                ) : null}
                {check.note ? <p className={styles.advice}>{check.note}</p> : null}
              </li>
            ))}
          </ul>
        </PageSection>
      ) : null}

      {runs.length > 0 ? (
        <PageSection
          title="Uso do modelo de IA"
          description="O que foi enviado e o que voltou. O modelo só propõe: o que não citou uma linha do diff foi descartado."
        >
          <ul className={styles.plain}>
            {runs.map((run) => (
              <li key={run.purpose}>
                {run.purpose === 'requirements' ? 'Critérios de aceite' : 'Revisão do diff'}:{' '}
                {run.state === 'used'
                  ? `${run.model ?? 'modelo'}, ${run.inputTokens} tokens de entrada e ${run.outputTokens} de saída, ${run.accepted} resposta(s) aproveitada(s) e ${run.discarded} descartada(s).`
                  : run.state === 'skipped'
                    ? 'não rodou.'
                    : `falhou (${run.failureCode ?? 'erro'}).`}
              </li>
            ))}
          </ul>
        </PageSection>
      ) : null}
    </>
  );
}
