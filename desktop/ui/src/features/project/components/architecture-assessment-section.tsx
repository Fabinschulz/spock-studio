import { CollapsibleSection, PageSection, ResourceView, StatusLabel } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import type { ProjectArchitecture } from '@/shared/schema';
import { Button, TextField } from '@mariliz/ui-kit';

import type { ArchitectureResource } from '../hooks/use-architecture';
import styles from '../project-page.module.scss';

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
  const { state: copyState, copy } = useCopyToClipboard();

  return (
    <PageSection
      title="Avaliação do seu agente"
      action={
        <Button type="button" variant="outlined" size="small" onClick={architecture.reload}>
          Ler de novo
        </Button>
      }
    >
      <ResourceView
        resource={architecture}
        loading="Lendo a arquitetura do projeto…"
        fallbackError="Não foi possível ler a arquitetura do projeto."
      >
        {(value) => (
          <>
            {value.assessment ? <AssessmentView assessment={value.assessment} /> : null}
            <CollapsibleSection
              title={value.assessment ? 'Pedir uma nova avaliação' : 'Pedir a avaliação ao agente'}
              defaultOpen={!value.assessment}
            >
              <p className={styles.meta}>
                Sem chave de IA no Spock: no Claude Code ou em outro agente com o MCP do Spock, cole o pedido abaixo. O
                agente avalia o código contra as referências da pasta Organização e grava em{' '}
                <span className={styles.mono}>{value.assessmentPath}</span>; o Spock confere cada arquivo, referência e
                achado citado.
              </p>
              <TextField
                label="Pedido para o agente"
                multiline
                minRows={3}
                fullWidth
                value={assessmentAgentPrompt}
                onFocus={(event) => event.target.select()}
                slotProps={{ input: { readOnly: true } }}
              />
              <Button type="button" variant="outlined" color="inherit" onClick={() => void copy(assessmentAgentPrompt)}>
                {copyState === 'copied' ? 'Copiado' : 'Copiar pedido'}
              </Button>
            </CollapsibleSection>
          </>
        )}
      </ResourceView>
    </PageSection>
  );
}

function AssessmentView({ assessment }: { assessment: Assessment }) {
  const failed = assessment.checks.filter((check) => !check.passed);
  return (
    <div aria-label="Avaliação gravada">
      <p className={styles.meta}>
        {assessment.valid ? (
          <StatusLabel tone="success">Conferida pelo Spock</StatusLabel>
        ) : (
          <StatusLabel tone="warning">{failed.length} verificação(ões) falhando</StatusLabel>
        )}{' '}
        {assessment.summary}
      </p>
      {failed.length > 0 ? (
        <ul className={styles.plainList} aria-label="Verificações da avaliação">
          {failed.map((check) => (
            <li key={check.id} className={styles.warning}>
              {check.description}
              {check.detail ? ` (${check.detail})` : ''}
            </li>
          ))}
        </ul>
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
        <>
          <h3 className={styles.subsection}>Convenções do projeto</h3>
          <ul className={styles.plainList} aria-label="Convenções do projeto">
            {assessment.conventions.map((convention) => (
              <li key={convention.title}>
                {convention.title} <span className={styles.meta}>· {convention.files.join(', ')}</span>
              </li>
            ))}
          </ul>
        </>
      ) : null}
    </div>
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
  if (divergences.length === 0) return null;
  return (
    <>
      <h3 className={styles.subsection}>
        <StatusLabel tone={tone}>{label}</StatusLabel> {divergences.length} divergência(s)
      </h3>
      <ul className={styles.rows} aria-label={`Divergências de ${label.toLowerCase()}`}>
        {divergences.map((divergence) => (
          <li key={divergence.title} className={styles.row}>
            <span>
              <span className={styles.rowTitle}>
                {divergence.id} · {divergence.title}
              </span>
              <span className={styles.meta}> · {divergence.description}</span>
              <br />
              <span className={styles.meta}>Próximo passo: {divergence.recommendation}</span>
              <br />
              <span className={styles.mono}>
                {[
                  ...divergence.files,
                  ...divergence.references,
                  ...divergence.findings.map((code) => `[${code}]`)
                ].join(' · ')}
              </span>
            </span>
          </li>
        ))}
      </ul>
    </>
  );
}
