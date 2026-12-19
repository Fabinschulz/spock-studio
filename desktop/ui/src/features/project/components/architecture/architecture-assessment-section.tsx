import { RefreshButton } from '@/shared/components/ui/molecules';
import {
  AgentPrompt,
  AppIcon,
  Disclosure,
  EmptyPanel,
  InlineNotice,
  MetricGrid,
  MetricItem,
  PageSection,
  ResourceView,
  StatusChip,
  StepList
} from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import type { ProjectArchitecture } from '@/shared/schema';
import { cn, plural } from '@/shared/utils';

import { ruleLabel } from '../../domain/architecture-findings';
import type { ArchitectureResource } from '../../hooks/use-architecture';
import styles from './architecture.module.scss';

type Assessment = NonNullable<ProjectArchitecture['assessment']>;
type Divergence = Assessment['divergences'][number];

const CLASSIFICATIONS: readonly { id: string; label: string; tone: 'danger' | 'warning' | 'neutral' }[] = [
  { id: 'risk', label: 'Risco', tone: 'danger' },
  { id: 'cost', label: 'Custo', tone: 'warning' },
  { id: 'style', label: 'Estilo', tone: 'neutral' }
];

/** Pedido pronto para colar no agente que tem o MCP do Spock; o roteiro completo vem da ferramenta. */
export const assessmentAgentPrompt = [
  'Use a ferramenta spock_architecture_assessment_prepare do Spock para avaliar a arquitetura deste projeto.',
  'Leia os arquivos que for citar, grave a avaliação onde a ferramenta indicar e confira com spock_architecture_assessment_check até passar.',
  'Não mude o código: eu leio a avaliação no Spock e decido os próximos passos.'
].join('\n');

/**
 * No modo Sessão: o Spock descreve o código sem modelo, o agente que a pessoa já usa avalia contra as referências e
 * grava no projeto, e este painel mostra a avaliação conferida. Nada aqui muda o código.
 */
export function AssessmentSection({ architecture }: { architecture: ArchitectureResource }) {
  return (
    <PageSection
      title="Avaliação do seu agente"
      description="O agente avalia o código contra a pasta Organização; o Spock confere as citações. Nada aqui muda o código."
      action={<RefreshButton label="Ler de novo" onClick={architecture.reload} />}
    >
      <ResourceView
        resource={architecture}
        loading="Lendo a arquitetura do projeto…"
        fallbackError="Não foi possível ler a arquitetura do projeto."
      >
        {(value) =>
          value.assessment ? (
            <>
              <AssessmentView assessment={value.assessment} />
              <Disclosure summary="Pedir uma nova avaliação">
                <RequestSteps path={value.assessmentPath} />
              </Disclosure>
            </>
          ) : (
            <>
              <EmptyPanel
                icon={<AppIcon name="architecture" size="inherit" />}
                title="Ainda não há avaliação gravada"
                steps={[
                  'Cole no seu agente o pedido que está em "Como pedir a avaliação", logo abaixo.',
                  'O agente grava a avaliação e confere com o Spock.',
                  'Use "Ler de novo" para ver o resultado aqui.'
                ]}
              >
                Peça a avaliação ao seu agente. Ela aparece aqui assim que for gravada.
              </EmptyPanel>
              <Disclosure summary="Como pedir a avaliação">
                <RequestSteps path={value.assessmentPath} />
              </Disclosure>
            </>
          )
        }
      </ResourceView>
    </PageSection>
  );
}

function RequestSteps({ path }: { path: string }) {
  return (
    <StepList
      aria-label="Passos para pedir a avaliação"
      steps={[
        {
          id: 'agent',
          title: 'Abra o seu agente',
          description: <p>No Claude Code ou em outro agente com o MCP do Spock. Não precisa de chave de IA no Spock.</p>
        },
        {
          id: 'prompt',
          title: 'Cole este pedido',
          description: <p>O roteiro completo vem da ferramenta do Spock; o agente não muda o código.</p>,
          content: <AgentPrompt prompt={assessmentAgentPrompt} />
        },
        {
          id: 'save',
          title: 'O agente grava a avaliação',
          description: (
            <p>
              Ele avalia o código contra as referências da pasta Organização, grava em{' '}
              <code className={styles.inlinePath}>{path}</code> e confere com{' '}
              <code className={styles.tool}>spock_architecture_assessment_check</code> até passar.
            </p>
          )
        },
        {
          id: 'check',
          title: 'Confira o resultado aqui',
          description: (
            <p>
              O Spock confere cada arquivo, referência e achado citado. Use <strong>Ler de novo</strong>: a avaliação
              aparece com o selo Conferida pelo Spock ou com as verificações que não passaram.
            </p>
          )
        }
      ]}
    />
  );
}

function AssessmentView({ assessment }: { assessment: Assessment }) {
  const failed = assessment.checks.filter((check) => !check.passed);
  const passed = assessment.checks.length - failed.length;
  return (
    <section aria-label="Avaliação gravada" className={styles.assessment}>
      <div className={styles.resultHead}>
        {assessment.valid ? (
          <StatusChip tone="success">Conferida pelo Spock</StatusChip>
        ) : (
          <StatusChip tone="warning">{failed.length} verificação(ões) falhando</StatusChip>
        )}
        <code className={styles.resultPath}>{assessment.path}</code>
      </div>
      {assessment.summary ? <p className={styles.lead}>{assessment.summary}</p> : null}

      <MetricGrid aria-label="Resumo da avaliação" density="compact">
        {CLASSIFICATIONS.map((kind) => {
          const count = assessment.divergences.filter((divergence) => divergence.classification === kind.id).length;
          return (
            <MetricItem
              key={kind.id}
              label={kind.label}
              value={count}
              tone={count > 0 && kind.tone !== 'neutral' ? kind.tone : 'neutral'}
              hint={plural(count, 'divergência', 'divergências')}
            />
          );
        })}
        <MetricItem label="Convenções" value={assessment.conventions.length} hint="O que o projeto faz de propósito" />
        <MetricItem
          label="Verificações"
          value={`${passed}/${assessment.checks.length}`}
          tone={failed.length > 0 ? 'warning' : 'neutral'}
          hint={failed.length > 0 ? 'Nem todas passaram' : 'Todas passaram'}
        />
      </MetricGrid>

      {failed.length > 0 ? (
        <InlineNotice tone="warning" title="O que o Spock não conseguiu conferir">
          <ul className={styles.checks} aria-label="Verificações da avaliação">
            {failed.map((check) => (
              <li key={check.id}>
                {check.description}
                {check.detail ? ` (${check.detail})` : ''}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}

      {CLASSIFICATIONS.map((kind) => (
        <DivergenceGroup
          key={kind.id}
          label={kind.label}
          tone={kind.tone}
          divergences={assessment.divergences.filter((divergence) => divergence.classification === kind.id)}
        />
      ))}

      {assessment.conventions.length > 0 ? (
        <div className={styles.group}>
          <div className={styles.groupHead}>
            <h3 className={styles.groupTitle}>Convenções do projeto</h3>
            <span className={styles.groupHint}>O que o projeto faz de propósito e deve continuar.</span>
          </div>
          <ul className={styles.conventions} aria-label="Convenções do projeto">
            {assessment.conventions.map((convention) => (
              <li key={convention.title} className={styles.convention}>
                <span className={styles.conventionTitle}>{convention.title}</span>
                <Citations items={convention.files} mono />
              </li>
            ))}
          </ul>
        </div>
      ) : null}
    </section>
  );
}

function DivergenceGroup({
  label,
  tone,
  divergences
}: {
  label: string;
  tone: 'danger' | 'warning' | 'neutral';
  divergences: Divergence[];
}) {
  const { t } = useLocale();
  if (divergences.length === 0) return null;
  return (
    <div className={styles.group}>
      <div className={styles.groupHead}>
        <h3 className={styles.groupTitle}>
          <StatusChip tone={tone}>{label}</StatusChip>
        </h3>
        <span className={styles.groupHint}>{plural(divergences.length, 'divergência', 'divergências')}</span>
      </div>
      <ul className={styles.findings} aria-label={`Divergências de ${label.toLowerCase()}`}>
        {divergences.map((divergence) => (
          <li
            key={divergence.title}
            className={cn(
              styles.finding,
              tone === 'danger' && styles.findingDanger,
              tone === 'warning' && styles.findingWarning
            )}
          >
            <div className={styles.divergenceHead}>
              <span className={styles.idBadge}>{divergence.id}</span>
              <h4 className={styles.findingTitle}>{divergence.title}</h4>
            </div>
            <p className={styles.description}>{divergence.description}</p>
            <div className={styles.nextStep}>
              <span className={styles.nextLabel}>Próximo passo</span>
              <p>{divergence.recommendation}</p>
            </div>
            <dl className={styles.citations}>
              {divergence.files.length > 0 ? (
                <div>
                  <dt>Arquivos</dt>
                  <dd>
                    <Citations items={divergence.files} mono />
                  </dd>
                </div>
              ) : null}
              {divergence.references.length > 0 ? (
                <div>
                  <dt>Referências</dt>
                  <dd>
                    <Citations items={divergence.references} />
                  </dd>
                </div>
              ) : null}
              {divergence.findings.length > 0 ? (
                <div>
                  <dt>Achados do Spock</dt>
                  <dd>
                    <Citations items={divergence.findings.map((code) => ruleLabel(code, t))} />
                  </dd>
                </div>
              ) : null}
            </dl>
          </li>
        ))}
      </ul>
    </div>
  );
}

function Citations({ items, mono = false }: { items: readonly string[]; mono?: boolean }) {
  return (
    <ul className={styles.citationList}>
      {items.map((item) => (
        <li key={item} className={cn(styles.citation, mono && styles.citationMono)}>
          {item}
        </li>
      ))}
    </ul>
  );
}
