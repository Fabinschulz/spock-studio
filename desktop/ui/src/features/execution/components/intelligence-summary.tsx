import { StatusChip } from '@/shared/components/ui';
import type { ExecutionIntelligence, IntelligenceCarry, IntelligenceInspection } from '@/shared/schema';
import { Tooltip } from '@mariliz/ui-kit';

import styles from './intelligence-summary.module.scss';

interface IntelligenceSummaryProps {
  /** O que o preparo levou para a branch da tarefa; vale depois de preparar. */
  carry?: IntelligenceCarry | null;
  /** O que o repositório já traz e o que foi conferido nesta máquina; vale antes de preparar, num clone novo e depois. */
  inspection?: IntelligenceInspection | null;
  /** O que nasceu de inteligência durante a tarefa, fora do lock do Spock. */
  execution?: ExecutionIntelligence | null;
  /** O Harness está no commit-base: o que a inspeção encontrou veio do repositório (um clone novo), e não da pasta de quem o aplicou. */
  fromRepository?: boolean;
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

const DECISIVE = new Set(['attention', 'pending', 'born']);

const KIND_LABEL: Record<string, string> = {
  knowledge: 'conhecimento',
  decision: 'decisão',
  architecture: 'arquitetura',
  skill: 'skill',
  rule: 'regra',
  agent: 'agente'
};
const CHANGE_LABEL = { created: 'criado', modified: 'alterado', removed: 'removido' } as const;
const ORIGIN_LABEL = { spock: 'pelo Spock', agent: 'pelo agente', person: 'por uma pessoa' } as const;
const CHECK_LABEL = { ok: 'em ordem', pending: 'pendente', attention: 'revisar' } as const;

interface IndicatorData {
  id: string;
  /** O texto inteiro do indicador, com o número. */
  text: string;
  /** O que o número quer dizer, em linguagem simples. */
  help: string;
  attention?: boolean;
}

/**
 * A inteligência do projeto (Harness, regras, MCP, conhecimento) em estados separados e números, com o detalhe em listas que se abrem.
 * Não decide nada: o motor já classificou cada arquivo e fez cada conferência; aqui só se mostra o que foi recuperado do repositório,
 * criado, atualizado, reaproveitado, validado, o que está pendente e o que vai no PR.
 */
export function IntelligenceSummary({
  carry,
  inspection,
  execution,
  fromRepository = false
}: IntelligenceSummaryProps) {
  const carried = carry && carry.state !== 'not_applied' ? carry : null;
  const inspected = inspection && inspection.state !== 'not_applied' ? inspection : null;
  const born = execution && execution.items.length > 0 ? execution : null;
  if (!carried && !inspected && !born) return null;

  const indicators = indicatorsOf(carried, inspected, born, fromRepository);
  // Só três números mudam uma decisão; o resto da contagem e as listas ficam a um clique, em "Detalhes da inteligência".
  const decisive = indicators.filter((indicator) => DECISIVE.has(indicator.id));
  const rest = indicators.filter((indicator) => !DECISIVE.has(indicator.id));
  const attentionLines = inspected?.attention ?? [];
  const shown = carried?.items.filter((item) => item.action !== 'excluded') ?? [];
  const setup = inspected ? inspected.pending : (carried?.localSetup ?? []);

  return (
    <section className={styles.root} aria-label="Inteligência do projeto" data-testid="intelligence-summary">
      <div className={styles.header}>
        <h3 className={styles.title}>Inteligência do projeto</h3>
        {headline(carried, inspected, fromRepository)}
      </div>
      {carried ? <p className={styles.hint}>{carried.message}</p> : null}
      <ul className={styles.counts} aria-label="Resumo">
        {decisive.map((indicator) => (
          <Indicator key={indicator.id} indicator={indicator} />
        ))}
      </ul>

      {attentionLines.length > 0 ? (
        <details className={styles.details} open>
          <summary>O que revisar</summary>
          <ul>
            {attentionLines.map((line) => (
              <li key={line} className={styles.attention}>
                {line}
              </li>
            ))}
          </ul>
        </details>
      ) : null}

      <details className={styles.details}>
        <summary>Detalhes da inteligência</summary>
        {rest.length > 0 ? (
          <ul className={styles.counts} aria-label="Contagem completa">
            {rest.map((indicator) => (
              <Indicator key={indicator.id} indicator={indicator} />
            ))}
          </ul>
        ) : null}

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

        {born ? <BornList execution={born} /> : null}

        {inspected && inspected.checks.length > 0 ? (
          <details className={styles.details}>
            <summary>O que o Spock conferiu</summary>
            <ul>
              {inspected.checks.map((check) => (
                <li key={check.id} className={check.status === 'ok' ? undefined : styles.attention}>
                  {check.label} ({CHECK_LABEL[check.status]}): {check.detail}
                  {check.nextStep ? ` ${check.nextStep}` : ''}
                </li>
              ))}
            </ul>
          </details>
        ) : null}

        {setup.length > 0 ? (
          <details className={styles.details}>
            <summary>Falta configurar nesta máquina</summary>
            <ul>
              {setup.map((step) => (
                <li key={step}>{step}</li>
              ))}
            </ul>
          </details>
        ) : null}
      </details>

      {carried?.commit ? (
        <p className={styles.hint}>
          Vai no PR como um commit à parte ({carried.commit.slice(0, 10)}), separado do código da tarefa.
        </p>
      ) : null}

      {inspected?.nextStep ? (
        <p className={styles.hint}>
          <strong>Próximo passo:</strong> {inspected.nextStep}
        </p>
      ) : null}
    </section>
  );
}

function Indicator({ indicator }: { indicator: IndicatorData }) {
  return (
    <li className={indicator.attention ? styles.attention : undefined}>
      <Tooltip title={indicator.help}>
        <button type="button" className={styles.term}>
          {indicator.text}
        </button>
      </Tooltip>
    </li>
  );
}

function headline(carry: IntelligenceCarry | null, inspection: IntelligenceInspection | null, fromRepository: boolean) {
  if (carry) {
    const failed = carry.state === 'failed' || carry.state === 'uncommitted';
    return (
      <StatusChip tone={failed || carry.counts.attention > 0 ? 'warning' : 'success'}>
        {failed ? 'Atenção' : carry.state === 'carried' ? 'Levada para a branch' : 'Já estava na base'}
      </StatusChip>
    );
  }
  if (!inspection) return null;
  const attention = inspection.state === 'attention';
  return (
    <StatusChip tone={attention ? 'warning' : 'success'}>
      {attention ? 'Precisa de atenção' : fromRepository ? 'Recuperada do repositório' : 'Aplicada no projeto'}
    </StatusChip>
  );
}

function indicatorsOf(
  carry: IntelligenceCarry | null,
  inspection: IntelligenceInspection | null,
  execution: ExecutionIntelligence | null,
  fromRepository: boolean
): IndicatorData[] {
  const list: IndicatorData[] = [];

  if (inspection && fromRepository)
    list.push({
      id: 'recovered',
      text: `Recuperados do repositório: ${inspection.recovered}`,
      help: 'Arquivos que o repositório já trouxe e que estão como o Spock os gravou. Um clone novo não precisa refazer nada deles.'
    });

  if (carry) {
    list.push(
      {
        id: 'created',
        text: `Criados: ${carry.counts.created}`,
        help: 'Arquivos que não existiam na tarefa e foram criados.'
      },
      {
        id: 'updated',
        text: `Atualizados: ${carry.counts.updated}`,
        help: 'Arquivos de uma versão anterior do Spock, atualizados.'
      },
      {
        id: 'reused',
        text: `Já estavam na base: ${carry.counts.reused}`,
        help: 'Já estavam iguais na base: nada foi regravado, e por isso não entram no PR.'
      },
      {
        id: 'attention',
        text: `Precisam de atenção: ${carry.counts.attention}`,
        help: 'Editados à mão ou bloqueados: o Spock não os alterou.',
        attention: carry.counts.attention > 0
      }
    );
  } else if (inspection) {
    for (const asset of inspection.assets)
      list.push({
        id: `asset-${asset.category}`,
        text: `${asset.label}: ${asset.intact}/${asset.total}`,
        help: `${asset.intact} de ${asset.total} arquivos estão como o Spock os gravou.`
      });
  }

  if (inspection && inspection.checks.length > 0) {
    const done = inspection.checks.filter((check) => check.status === 'ok').length;
    const open = inspection.checks.length - done;
    list.push(
      {
        id: 'validated',
        text: `Validações feitas: ${done}`,
        help: 'Conferências que o Spock fez sem executar código do projeto: arquivos como o Spock os gravou, segredo, comando spock e variáveis dos bancos.'
      },
      {
        id: 'pending',
        text: `Validações pendentes: ${open}`,
        help: 'O que ainda falta nesta máquina ou pede revisão. O detalhe e o próximo passo estão abaixo.',
        attention: open > 0
      }
    );
  }

  if (execution)
    list.push({
      id: 'born',
      text: `Criados na tarefa: ${execution.counts.created + execution.counts.modified + execution.counts.removed}`,
      help: 'Conhecimento, decisões, arquitetura, skills, regras e agentes que nasceram ou mudaram durante a tarefa, fora do que o Spock levou.',
      attention: execution.counts.attention > 0
    });

  if (carry || execution) {
    const inPullRequest = (carry?.counts.inPullRequest ?? 0) + (execution?.counts.inPullRequest ?? 0);
    list.push({
      id: 'in-pr',
      text: `Incorporados ao PR: ${inPullRequest}`,
      help: 'Arquivos de inteligência que já estão num commit da branch da tarefa e, por isso, vão no PR. O que ainda não foi commitado não conta.'
    });
  }
  return list;
}

function BornList({ execution }: { execution: ExecutionIntelligence }) {
  const { counts } = execution;
  return (
    <details className={styles.details}>
      <summary>O que nasceu durante a tarefa</summary>
      <ul>
        {execution.items.map((item) => (
          <li key={item.path} className={item.reason ? styles.attention : undefined}>
            <code>{item.path}</code>: {KIND_LABEL[item.kind] ?? item.kind} {CHANGE_LABEL[item.change]}{' '}
            {ORIGIN_LABEL[item.origin]}
            {item.committed ? '' : ', ainda sem commit'}
            {item.reason ? ` (não commite sem revisar: ${item.reason})` : ''}
          </li>
        ))}
      </ul>
      {counts.uncommitted > 0 ? (
        <p className={styles.hint}>
          {counts.uncommitted} arquivo(s) só existem na pasta da tarefa. O Spock não commita nada por causa deles: eles
          entram no PR depois de commitados.
        </p>
      ) : null}
      {execution.truncated ? <p className={styles.hint}>A lista passou do limite e foi cortada.</p> : null}
    </details>
  );
}
