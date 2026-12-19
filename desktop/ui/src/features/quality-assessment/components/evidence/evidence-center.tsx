import type { EngineClient } from '@/shared/api';
import { InlineNotice, PageSection, SelectInput, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { AssessmentExecution, EvidenceComment } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import { defaultStep, imageAtStep, screenshotsOf, stepLog } from '../../domain/evidence';
import { formatDuration } from '../../domain/metrics';
import { shortHash } from '../../domain/labels';
import { commentAt } from '../../domain/package';
import { readEvidenceComments, readEvidenceImage } from '../../service/assessment-api';
import styles from './evidence.module.scss';
import stageStyles from '../common/browser-stage.module.scss';
import commonStyles from '../common/common.module.scss';
import { EvidenceCommentBox } from './evidence-comment';
import { EvidencePackage } from './evidence-package';

interface EvidenceCenterProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  execution: AssessmentExecution;
}

/**
 * A central de evidências: a tela como ela ficou depois de cada passo, ao lado do registro do passo a passo até a conclusão. A imagem
 * é a que o motor guardou (PNG, sem borrão e sem vídeo), com só a senha e o campo da credencial de teste cobertos; o motor a entrega
 * depois de conferir o hash do resultado. Cenário sem nenhuma imagem (só API, ou a imagem foi recusada) mostra só o registro.
 */
export function EvidenceCenter({ client, projectId, assessmentId, execution }: EvidenceCenterProps) {
  const scenarios = execution.scenarios.filter((scenario) => scenario.steps.length > 0);
  const [scenarioId, setScenarioId] = useState<string | null>(null);
  const scenario = scenarios.find((item) => item.scenarioId === scenarioId) ?? scenarios[0];
  const [picked, setPicked] = useState<{ scenarioId: string; step: number } | null>(null);
  const loadComments = useCallback(
    () => readEvidenceComments(client, projectId, assessmentId),
    [client, projectId, assessmentId]
  );
  const stored = useAsyncResource(loadComments);
  const [edited, setEdited] = useState<{ comments: EvidenceComment[]; revision: number } | null>(null);
  if (!scenario) return null;

  // O que a pessoa acabou de gravar vale mais que a leitura do começo; o motor devolve a lista inteira a cada gravação.
  const comments = edited?.comments ?? (stored.status === 'ready' ? stored.value : []);

  const step = picked?.scenarioId === scenario.scenarioId ? picked.step : defaultStep(scenario);
  const shots = screenshotsOf(scenario);
  const log = stepLog(scenario);
  const shown = imageAtStep(scenario, step);
  const last = scenario.steps.length - 1;
  const existing = commentAt(comments, scenario.scenarioId, step);

  return (
    <>
      <PageSection
        title="Evidências"
        description="A tela depois de cada passo, como a página mostrou, e ao lado o registro do que o Spock fez. Só a senha e o campo da credencial de teste saem cobertos; o resto da imagem é a página como estava."
      >
        {scenarios.length > 1 ? (
          <SelectInput
            label="Cenário"
            value={scenario.scenarioId}
            onChange={(event) => setScenarioId(String(event.target.value))}
            options={scenarios.map((item) => ({ label: item.title, value: item.scenarioId }))}
          />
        ) : null}
        <div className={styles.evidenceGrid}>
          <div className={styles.evidenceShot}>
            <div className={commonStyles.actions}>
              <Button
                type="button"
                variant="outlined"
                size="small"
                disabled={step <= 0}
                onClick={() => setPicked({ scenarioId: scenario.scenarioId, step: step - 1 })}
              >
                Passo anterior
              </Button>
              <Button
                type="button"
                variant="outlined"
                size="small"
                disabled={step >= last}
                onClick={() => setPicked({ scenarioId: scenario.scenarioId, step: step + 1 })}
              >
                Próximo passo
              </Button>
              <span className={commonStyles.muted}>{`Passo ${step + 1} de ${scenario.steps.length}`}</span>
            </div>
            {shown ? (
              <ShotImage
                key={shown.evidence.file}
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                file={shown.evidence.file}
                alt={`A página depois do passo ${shown.evidence.stepIndex + 1} do cenário ${scenario.title}`}
                caption={
                  shown.own
                    ? `Passo ${step + 1} · impressão ${shortHash(shown.evidence.sha256)}`
                    : `Mesma tela do passo ${shown.evidence.stepIndex + 1}: o passo ${step + 1} não a mudou · impressão ${shortHash(shown.evidence.sha256)}`
                }
              />
            ) : (
              <InlineNotice tone="info">
                {shots.length === 0
                  ? 'Este cenário não deixou imagem da tela. Um passo que usa a credencial nunca deixa, e uma página que mostra a credencial de teste também não.'
                  : 'Ainda não havia imagem neste passo: a primeira vem de um passo mais adiante.'}
              </InlineNotice>
            )}
            {/* Só depois da leitura dos comentários: a caixa parte do texto gravado, e uma leitura que chega no meio da digitação o apagaria. */}
            {stored.status === 'loading' ? null : (
              <EvidenceCommentBox
                key={`${scenario.scenarioId}:${step}`}
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                scenarioId={scenario.scenarioId}
                stepIndex={step}
                existing={existing}
                onSaved={(next) => setEdited({ comments: next, revision: (edited?.revision ?? 0) + 1 })}
              />
            )}
          </div>
          <aside className={styles.evidenceLog} aria-label="Registro do passo a passo">
            <h3 className={styles.evidenceLogTitle}>Registro do passo a passo</h3>
            <ol className={styles.evidenceSteps}>
              {log.map((row) => (
                <li key={row.index} data-current={row.index === step ? 'true' : undefined}>
                  <button
                    type="button"
                    className={styles.evidenceStep}
                    aria-current={row.index === step ? 'step' : undefined}
                    onClick={() => setPicked({ scenarioId: scenario.scenarioId, step: row.index })}
                  >
                    <span className={styles.evidenceStepHead}>
                      <span>{`${row.index + 1}. ${row.kind}`}</span>
                      <StatusChip tone={row.tone}>{row.stateLabel}</StatusChip>
                    </span>
                    <span className={commonStyles.muted}>{formatDuration(row.durationMs)}</span>
                    {row.detail ? <span className={commonStyles.mono}>{row.detail}</span> : null}
                  </button>
                </li>
              ))}
            </ol>
            {scenario.reason ? <p className={commonStyles.muted}>{scenario.reason}</p> : null}
          </aside>
        </div>
      </PageSection>
      <EvidencePackage
        client={client}
        projectId={projectId}
        assessmentId={assessmentId}
        revision={edited?.revision ?? 0}
      />
    </>
  );
}

interface ShotImageProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  file: string;
  alt: string;
  caption: string;
}

function ShotImage({ client, projectId, assessmentId, file, alt, caption }: ShotImageProps) {
  const load = useCallback(
    () => readEvidenceImage(client, projectId, assessmentId, file),
    [client, projectId, assessmentId, file]
  );
  const resource = useAsyncResource(load);
  if (resource.status === 'loading') return <p className={commonStyles.muted}>Lendo a imagem…</p>;
  if (resource.status === 'error') {
    return (
      <InlineNotice tone="warning">
        A imagem não está mais no disco ou não confere com a impressão registrada no resultado. O registro ao lado
        continua valendo.
      </InlineNotice>
    );
  }
  return (
    <figure className={stageStyles.frameFigure}>
      <img className={stageStyles.frame} src={`data:${resource.value.mime};base64,${resource.value.data}`} alt={alt} />
      <figcaption className={stageStyles.stageCaption}>{caption}</figcaption>
    </figure>
  );
}
