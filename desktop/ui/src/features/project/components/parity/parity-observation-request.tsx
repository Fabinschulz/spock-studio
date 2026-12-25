import { DataApproval, shortHash } from '@/features/quality-assessment';
import type { EngineClient } from '@/shared/api';
import { ConfirmGate, InlineNotice, SelectInput } from '@/shared/components';
import type { Resource } from '@/shared/hooks';
import type { AssessmentSummary, ModernizationPair, ParityScenarioReview } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useState } from 'react';

import shared from '../modernization/modernization.module.scss';
import { sideLabel } from '../../domain/parity';
import {
  EMPTY_DRAFT,
  OBSERVED_SIDES,
  assessmentLabel,
  observeBlockers,
  observeRequest,
  runnableAssessments,
  scenariosWithWrites,
  unconfirmedWrites,
  type ObserveDraft,
  type ObservedSide,
  type SideData
} from '../../domain/parity-observation';
import { useSideAssessments, useSideData } from '../../hooks/use-parity-observation';
import type { ParityObserveRequest } from '../../service/project-api';
import styles from './parity.module.scss';

interface ParityObserveFormProps {
  client: EngineClient;
  pair: ModernizationPair;
  review: ParityScenarioReview;
  /** Há uma observação com execução em curso: um pedido novo seria recusado pelo motor. */
  running: boolean;
  busy: boolean;
  onObserve: (request: ParityObserveRequest) => void;
}

/**
 * O pedido de execução nos dois lados. A pessoa escolhe a avaliação do sistema de cada projeto, aprova os dados de teste de
 * cada lado como na avaliação do sistema, confirma os cenários que escrevem e aprova os cenários pela impressão. Nada aqui
 * é gravado: o que vale é o que vai no pedido, e quem recusa de verdade é o motor.
 */
export function ParityObserveForm({ client, pair, review, running, busy, onObserve }: ParityObserveFormProps) {
  const [draft, setDraft] = useState<ObserveDraft>(EMPTY_DRAFT);
  const assessments = {
    legacy: useSideAssessments(client, pair.legacy.projectId),
    modern: useSideAssessments(client, pair.modern.projectId)
  };
  const data: Record<ObservedSide, SideData> = {
    legacy: useSideData(client, pair.legacy.projectId, draft.assessments.legacy),
    modern: useSideData(client, pair.modern.projectId, draft.assessments.modern)
  };
  const written = scenariosWithWrites(review);
  const blockers = observeBlockers(review, draft, data, running);
  const request = blockers.length === 0 ? observeRequest(review, draft, data) : null;
  const skipped = unconfirmedWrites(review, draft.confirmed);
  const approved = draft.approvedHash === review.hash;

  const choose = (side: ObservedSide, assessmentId: string) =>
    setDraft((current) => ({
      ...current,
      assessments: { ...current.assessments, [side]: assessmentId },
      // A aprovação dos dados é da avaliação que estava escolhida: trocar a avaliação pede aprovar de novo.
      data: { ...current.data, [side]: EMPTY_DRAFT.data[side] }
    }));

  return (
    <div className={shared.stack}>
      <div className={styles.split}>
        {OBSERVED_SIDES.map((side) => (
          <SidePicker
            key={side}
            side={side}
            projectName={pair[side].displayName}
            assessments={assessments[side]}
            chosen={draft.assessments[side]}
            data={data[side]}
            draft={draft}
            disabled={busy}
            onChoose={(assessmentId) => choose(side, assessmentId)}
            onDraft={setDraft}
          />
        ))}
      </div>

      {written.length > 0 ? (
        <fieldset className={shared.fieldset}>
          <legend>Cenários que escrevem na aplicação</legend>
          <p className={shared.lead}>
            Cada um destes altera dados nas duas aplicações. Só roda o que você marcar; o resto fica como não executado
            e sai como Sem dado.
          </p>
          {written.map((scenario) => (
            <Checkbox
              key={scenario.id}
              label={`${scenario.title}: ${scenario.writes.map((write) => `${write.method} ${write.path}`).join(', ')}`}
              checked={draft.confirmed.includes(scenario.id)}
              disabled={busy}
              onChange={(_, checked) =>
                setDraft((current) => ({
                  ...current,
                  confirmed: checked
                    ? [...current.confirmed, scenario.id]
                    : current.confirmed.filter((id) => id !== scenario.id)
                }))
              }
            />
          ))}
        </fieldset>
      ) : null}

      <Checkbox
        label={`Li os ${plural(review.scenarios.length, 'cenário', 'cenários')} e aprovo a execução nos dois lados (impressão ${shortHash(review.hash ?? '')})`}
        checked={approved}
        disabled={busy}
        onChange={(_, checked) => setDraft((current) => ({ ...current, approvedHash: checked ? review.hash : null }))}
      />

      {blockers.length > 0 ? (
        <ul className={styles.blockers} aria-label="O que falta para executar">
          {blockers.map((blocker) => (
            <li key={blocker}>{blocker}</li>
          ))}
        </ul>
      ) : null}

      <ConfirmGate
        label="Executar os cenários nos dois lados"
        confirmLabel="Executar nos dois lados"
        cancelLabel="Agora não"
        busy={busy}
        message={`Os ${plural(review.scenarios.length, 'cenário vira', 'cenários viram')} o plano de testes da avaliação escolhida em cada lado, no lugar do plano que ela tinha, e rodam em ${pair.legacy.displayName} e em ${pair.modern.displayName}.${skipped > 0 ? ` ${plural(skipped, 'cenário com escrita não foi confirmado e não roda', 'cenários com escrita não foram confirmados e não rodam')}.` : ''}`}
        onConfirm={() => (request ? onObserve(request) : undefined)}
      >
        {(ask) => (
          <div className={shared.decideActions}>
            <Button type="button" variant="contained" size="small" disabled={busy || request === null} onClick={ask}>
              {busy ? 'Pedindo a execução…' : 'Executar nos dois lados'}
            </Button>
          </div>
        )}
      </ConfirmGate>

      <p className={shared.lead}>
        Antes de começar, o Spock confere os dois lados: se um não pode executar, nenhum roda e a mensagem diz qual. Se
        o moderno não começar depois de o legado ter começado, a execução do legado é interrompida, nada é gravado como
        observação e você manda executar de novo.
      </p>
    </div>
  );
}

interface SidePickerProps {
  side: ObservedSide;
  projectName: string;
  assessments: Resource<AssessmentSummary[]>;
  chosen: string | null;
  data: SideData;
  draft: ObserveDraft;
  disabled: boolean;
  onChoose: (assessmentId: string) => void;
  onDraft: (update: (current: ObserveDraft) => ObserveDraft) => void;
}

function SidePicker({
  side,
  projectName,
  assessments,
  chosen,
  data,
  draft,
  disabled,
  onChoose,
  onDraft
}: SidePickerProps) {
  const title = `Avaliação do sistema do ${sideLabel(side)}`;

  if (assessments.status === 'error')
    return (
      <div className={styles.side}>
        <InlineNotice tone="danger">{`Não foi possível ler as avaliações do sistema de ${projectName}.`}</InlineNotice>
      </div>
    );
  if (assessments.status !== 'ready')
    return (
      <div className={styles.side}>
        <p className={shared.lead}>{`Lendo as avaliações do sistema de ${projectName}…`}</p>
      </div>
    );

  const runnable = runnableAssessments(assessments.value);
  const left = assessments.value.length - runnable.length;

  return (
    <div className={styles.side}>
      {runnable.length === 0 ? (
        <InlineNotice tone="warning">
          {`${projectName} não tem avaliação do sistema aberta com o ambiente conferido. Abra o projeto, vá em Avaliação do sistema, informe o endereço da aplicação e confira o ambiente; depois volte aqui.`}
        </InlineNotice>
      ) : (
        <SelectInput
          label={title}
          fullWidth
          disabled={disabled}
          value={chosen ?? ''}
          onChange={(event) => onChoose(String(event.target.value))}
          options={runnable.map((assessment) => ({ label: assessmentLabel(assessment), value: assessment.id }))}
        />
      )}
      {left > 0 && runnable.length > 0 ? (
        <p className={shared.lead}>
          {`${plural(left, 'avaliação ficou', 'avaliações ficaram')} de fora: canceladas ou sem o ambiente conferido.`}
        </p>
      ) : null}
      {data.state === 'failed' ? (
        <InlineNotice tone="danger">{`Não foi possível ler os dados de teste desta avaliação do ${sideLabel(side)}.`}</InlineNotice>
      ) : null}
      {data.view ? (
        <DataApproval
          data={data.view}
          approval={draft.data[side]}
          disabled={disabled}
          onChange={(approval) => onDraft((current) => ({ ...current, data: { ...current.data, [side]: approval } }))}
        />
      ) : null}
    </div>
  );
}
