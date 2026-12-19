import { Disclosure, InlineNotice, SurfaceCard } from '@/shared/components';
import type { BootJudgeVerdict, BootRecord, BootResult, BootStep, TaskBrief } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import {
  BRIEF_KIND_LABEL,
  BRIEF_RISK_LABEL,
  BRIEF_STEP_LABEL,
  BRIEF_WHEN_LABEL,
  OUTCOME_LABEL,
  withoutLimitationCode
} from '../../domain/boot-labels';
import { environmentKey, stopsTheRequest } from '../../domain/told-lines';
import styles from './boot-result-card.module.scss';

const STEP_LABEL: Record<BootStep['status'], string> = {
  pending: 'aguardando',
  running: 'em andamento',
  completed: 'feito',
  skipped: 'não se aplica',
  failed: 'falhou',
  blocked: 'bloqueado'
};

interface BootResultCardProps {
  record: BootRecord;
  /** Checklist determinístico (mesmo do spock_boot) em handoff de mudança/investigação. */
  brief?: TaskBrief | null;
  /** O que o resultado pede para a pessoa decidir ali mesmo, como a escolha de uma tarefa. */
  children?: ReactNode;
  onOpen: (route: string) => void;
  /**
   * Prepara o ambiente do projeto e volta a este pedido. Só quem sabe preparar ali mesmo (a Home) passa; sem ele o aviso
   * continua mandando para Configurar.
   */
  onPrepareEnvironment?: () => void;
  onChoose: (capabilityId: string) => void;
  onDismiss: () => void;
  /**
   * Linhas que um pedido anterior desta conversa já mostrou. O motor refaz os avisos de ambiente a cada pedido; o que a conversa
   * já disse fica recolhido, e só o que é novo aparece à vista. Um resultado que impede o pedido mostra tudo.
   */
  alreadySaid?: ReadonlySet<string>;
}

const NOTHING_SAID: ReadonlySet<string> = new Set();

/** Começo da linha que o motor grava quando a revisão terminou sem todos os juízes. */
const INCOMPLETE_REVIEW_PREFIX = 'Avaliação incompleta.';

const JUDGE_VERDICT_LABEL: Record<BootJudgeVerdict['verdict'], string> = {
  approved: 'aprovou',
  approved_with_warnings: 'aprovou com ressalvas',
  rejected: 'reprovou',
  inconclusive: 'inconclusivo',
  not_run: 'não rodou'
};

/** O estado do ambiente em palavras de quem usa, pelos números do motor; o texto do motor fala de Harness e fica para quem lê o detalhe. */
function environmentNoticeOf(harness: BootResult['harness'], canPrepare: boolean): string | null {
  if (!harness) return null;
  if (harness.state === 'absent')
    return canPrepare
      ? 'O Spock ainda não preparou o ambiente deste projeto. Prepare agora e o pedido continua de onde parou.'
      : 'O Spock ainda não preparou o ambiente deste projeto. Use Configurar para prepará-lo.';
  if (harness.state === 'drift') {
    const changed = harness.modified + harness.missing;
    return `${changed === 1 ? '1 arquivo preparado' : `${changed} arquivos preparados`} pelo Spock foi alterado ou está ausente. Atualize pelo Configurar.`;
  }
  return null;
}

/** O aviso do ambiente que a conversa já deu fica recolhido, com o mesmo conteúdo e a mesma ação. */
function Environment({ said, children }: { said: boolean; children: ReactNode }) {
  return said ? (
    <Disclosure summary="Ambiente do projeto: o aviso anterior continua valendo">{children}</Disclosure>
  ) : (
    <>{children}</>
  );
}

function List({ title, items, empty }: { title: string; items: readonly string[]; empty?: string }) {
  if (items.length === 0 && !empty) return null;
  return (
    <section className={styles.section}>
      <p className={styles.sectionTitle}>{title}</p>
      {items.length === 0 ? (
        <p className={styles.muted}>{empty}</p>
      ) : (
        <ul className={styles.list}>
          {items.map((item, index) => (
            // O motor não garante linhas diferentes entre si: o texto sozinho repetiria a chave.
            <li key={`${index}-${item}`}>{item}</li>
          ))}
        </ul>
      )}
    </section>
  );
}

/**
 * O que o Spock entendeu e o proximo passo ficam a vista; fontes/tools/juizes ficam no BootContextPanel ao lado.
 * O detalhe do que foi conferido fica recolhido: o cartao responde primeiro a "e agora?".
 */
export function BootResultCard({
  record,
  brief = null,
  children,
  onOpen,
  onPrepareEnvironment,
  onChoose,
  onDismiss,
  alreadySaid = NOTHING_SAID
}: BootResultCardProps) {
  const result = record.result;
  if (!result) {
    return (
      <InlineNotice tone="warning">
        O preparo foi interrompido antes de terminar. Peça de novo; o que já foi lido não se perde.
      </InlineNotice>
    );
  }

  const showChanges = result.outcome === 'answered' || result.outcome === 'prepared' || result.outcome === 'handoff';
  const said = stopsTheRequest(result.outcome) ? NOTHING_SAID : alreadySaid;
  const fresh = (lines: readonly string[]) => lines.filter((line) => !said.has(line));
  const freshProblems = fresh(result.problems);
  const saidProblems = result.problems.filter((line) => said.has(line));
  const done = fresh(result.done);
  const consulted = fresh(result.consulted);
  const validations = fresh(result.validations);
  const detailCount =
    done.length +
    consulted.length +
    (showChanges ? Math.max(result.changes.length, 1) : 0) +
    validations.length +
    fresh(result.pending).length;
  const required = new Set(brief?.plan.required ?? []);
  // Revisão sem todos os juízes não é aprovação: o que faltou aparece à vista, não só no detalhe recolhido.
  const verdicts = result.judges?.verdicts ?? [];
  // Só há o que retomar quando o motor reconheceu a atividade: é com ela que o pedido volta a rodar.
  const canPrepare = Boolean(onPrepareEnvironment && record.intent?.capabilityId);
  const environmentNotice = environmentNoticeOf(result.harness, canPrepare);
  const environment = environmentKey(result.harness);
  const environmentSaid = environment !== null && said.has(environment);
  const incompleteReview = result.judges?.capabilityId
    ? result.pending.filter((line) => line.startsWith(INCOMPLETE_REVIEW_PREFIX))
    : [];

  return (
    <SurfaceCard as="section" className={styles.card} aria-label="Resultado do preparo do pedido">
      {/* Só o desfecho é região viva: o cartão inteiro repetiria cada contador e cada botão da lista de tarefas dentro dele. */}
      <header className={styles.header} aria-live="polite">
        <span className={styles.badge} data-outcome={result.outcome}>
          {OUTCOME_LABEL[result.outcome]}
        </span>
        <h2 className={styles.headline}>{result.headline}</h2>
        {record.plan ? <p className={styles.muted}>Objetivo: {record.plan.objective}</p> : null}
      </header>

      {environmentNotice ? (
        <Environment said={environmentSaid}>
          <InlineNotice tone="warning" title="Ambiente do projeto">
            {environmentNotice}
            {canPrepare && result.harness?.state === 'absent' ? (
              <div className={styles.actions}>
                <Button variant="outlined" size="small" onClick={onPrepareEnvironment}>
                  Preparar e continuar
                </Button>
              </div>
            ) : null}
          </InlineNotice>
        </Environment>
      ) : null}

      {incompleteReview.length > 0 ? (
        <InlineNotice tone="warning" title="Avaliação incompleta">
          <ul className={styles.list}>
            {incompleteReview.map((line, index) => (
              <li key={`${index}-${line}`}>{line}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}

      {verdicts.length > 0 ? (
        <section className={styles.section} aria-label="Quem avaliou">
          <p className={styles.sectionTitle}>Quem avaliou</p>
          <ul className={styles.judges}>
            {verdicts.map((judge) => (
              <li key={judge.id} className={styles.judge} data-verdict={judge.verdict}>
                <span className={styles.judgeName}>{judge.name}</span>
                <span className={styles.judgeVerdict}>{JUDGE_VERDICT_LABEL[judge.verdict]}</span>
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {brief ? (
        <section className={styles.section} aria-label="Plano do pedido">
          <p className={styles.sectionTitle}>Plano do pedido</p>
          <p className={styles.muted}>
            Tipo {BRIEF_KIND_LABEL[brief.kind]}, risco {BRIEF_RISK_LABEL[brief.risk]}. Nada aqui executa: é o plano
            mínimo que o Spock montou pelos sinais do pedido.
          </p>
          <ol className={styles.checklist}>
            {brief.plan.steps.map((step) => (
              <li key={step.id}>
                <span className={styles.checkMeta}>
                  {BRIEF_WHEN_LABEL[step.when]} · {required.has(step.id) ? 'obrigatório' : 'opcional'}
                </span>
                <strong>{BRIEF_STEP_LABEL[step.id] ?? step.id}</strong>
              </li>
            ))}
          </ol>
          {brief.limitations.length > 0 ? (
            <List title="Limites deste plano" items={brief.limitations.map(withoutLimitationCode)} />
          ) : null}
          <Disclosure summary="Por que cada passo">
            <ul className={styles.list}>
              {brief.plan.steps.map((step) => (
                <li key={step.id}>
                  <strong>{BRIEF_STEP_LABEL[step.id] ?? step.id}</strong>
                  <span className={styles.muted}>
                    {' '}
                    ({step.id}): {step.why}
                  </span>
                </li>
              ))}
            </ul>
          </Disclosure>
        </section>
      ) : null}

      {result.attachmentRefs && result.attachmentRefs.length > 0 ? (
        <section className={styles.section}>
          <p className={styles.sectionTitle}>Anexos do pedido</p>
          <p className={styles.muted}>Só metadados registrados; o Spock ainda não lê o conteúdo dos arquivos.</p>
          <ul className={styles.list}>
            {result.attachmentRefs.map((attachment) => (
              <li key={attachment.id}>{attachment.name}</li>
            ))}
          </ul>
        </section>
      ) : null}

      {result.alternatives.length > 0 ? (
        <section className={styles.section}>
          <p className={styles.sectionTitle}>
            {result.outcome === 'needsClarification' ? 'Qual delas?' : 'Você pode ir por aqui'}
          </p>
          <ul className={styles.options}>
            {result.alternatives.map((alternative) => (
              <li key={alternative.capabilityId}>
                <Button variant="outlined" size="small" onClick={() => onChoose(alternative.capabilityId)}>
                  {alternative.name}
                </Button>
                <span className={styles.muted}> {alternative.reason}</span>
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {children}

      {freshProblems.length > 0 ? (
        <section className={styles.section}>
          <p className={styles.sectionTitle}>Problemas e limitações</p>
          <InlineNotice tone={result.outcome === 'failed' ? 'danger' : 'warning'}>
            <ul className={styles.list}>
              {freshProblems.map((problem, index) => (
                <li key={`${index}-${problem}`}>{problem}</li>
              ))}
            </ul>
          </InlineNotice>
        </section>
      ) : null}
      {saidProblems.length > 0 ? (
        <Disclosure summary={`Limitações que já avisei nesta conversa (${saidProblems.length})`}>
          <ul className={styles.list}>
            {saidProblems.map((problem, index) => (
              <li key={`${index}-${problem}`}>{problem}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}

      <footer className={styles.footer}>
        {result.nextStep ? <p className={styles.next}>Próximo passo: {result.nextStep}</p> : null}
        <div className={styles.actions}>
          <Button variant="text" color="inherit" onClick={onDismiss}>
            Fechar
          </Button>
          {result.route ? (
            <Button variant="contained" onClick={() => onOpen(result.route!)}>
              {result.routeLabel ?? 'Abrir'}
            </Button>
          ) : null}
        </div>
      </footer>

      {detailCount > 0 ? (
        <Disclosure summary="Ver o que foi conferido e alterado">
          <List title="O que foi feito" items={done} />
          <List title="O que foi consultado" items={consulted} />
          {showChanges ? (
            <List title="Alterações" items={result.changes} empty="Nenhuma alteração foi feita no projeto." />
          ) : null}
          <List title="O que foi conferido" items={validations} />
          <List title="Pendente" items={fresh(result.pending).filter((line) => !incompleteReview.includes(line))} />
        </Disclosure>
      ) : null}

      {record.steps.length > 0 ? (
        <Disclosure summary={`Ver as etapas (${record.steps.length})`}>
          <ol className={styles.steps}>
            {record.steps.map((step) => (
              <li key={step.id}>
                <strong>{step.title}</strong> <span className={styles.muted}>({STEP_LABEL[step.status]})</span>
                {step.summary ? <div>{step.summary}</div> : null}
              </li>
            ))}
          </ol>
        </Disclosure>
      ) : null}
    </SurfaceCard>
  );
}
