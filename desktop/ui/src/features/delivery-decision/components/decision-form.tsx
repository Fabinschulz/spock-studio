import { InputField } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { InlineNotice } from '@/shared/components/ui';
import type { CriticalAnalysis, DecisionKind } from '@/shared/schema/delivery-decision';
import { useId, useState, type FormEvent } from 'react';

import { parseEvidence } from '../domain/labels';
import type { DecisionInput } from '../service/delivery-decision-api';
import { AnalysisView } from './analysis-view';
import styles from './delivery-decision-panel.module.scss';

const MIN = 10;

const COPY: Record<DecisionKind, { title: string; submit: string; busy: string; reasonHelp: string }> = {
  approve_evaluation: {
    title: 'Aprovar a avaliação do Spock',
    submit: 'Aprovar a avaliação',
    busy: 'Aprovando…',
    reasonHelp: 'Por que a avaliação lhe parece certa.'
  },
  request_changes: {
    title: 'Pedir alterações',
    submit: 'Pedir alterações',
    busy: 'Pedindo…',
    reasonHelp: 'O que a entrega precisa mudar.'
  },
  reject: {
    title: 'Rejeitar a implementação',
    submit: 'Rejeitar e reabrir os passos',
    busy: 'Rejeitando…',
    reasonHelp: 'Por que a implementação não serve.'
  }
};

interface DecisionFormProps {
  kind: DecisionKind;
  analysis: CriticalAnalysis | null;
  /** O limite de iterações já foi atingido: só se continua subindo o limite, de propósito. */
  exhausted: boolean;
  maxIterations: number;
  busy: boolean;
  onSubmit: (input: DecisionInput) => void;
  onCancel: () => void;
}

/**
 * Aprovar a avaliação pede só o motivo. Pedir alterações e rejeitar pedem também o problema e o resultado esperado, porque é com eles que o próximo
 * ciclo recomeça; as duas fecham a iteração e reabrem só os passos que a análise mostra. Nada aqui toca o pull request.
 */
export function DecisionForm({
  kind,
  analysis,
  exhausted,
  maxIterations,
  busy,
  onSubmit,
  onCancel
}: DecisionFormProps) {
  const copy = COPY[kind];
  const closing = kind !== 'approve_evaluation';
  const headingId = useId();
  const [reason, setReason] = useState('');
  const [problem, setProblem] = useState('');
  const [expected, setExpected] = useState('');
  const [guidance, setGuidance] = useState('');
  const [evidence, setEvidence] = useState('');
  const [limit, setLimit] = useState(String(maxIterations + 1));

  const missing = [reason, ...(closing ? [problem, expected] : [])].some((text) => text.trim().length < MIN);
  const raised = Number(limit);
  const limitInvalid = closing && exhausted && !(Number.isInteger(raised) && raised > maxIterations && raised <= 10);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (missing || limitInvalid) return;
    onSubmit({
      kind,
      reason: reason.trim(),
      ...(closing
        ? {
            problem: problem.trim(),
            expected: expected.trim(),
            ...(guidance.trim() ? { guidance: guidance.trim() } : {}),
            evidence: parseEvidence(evidence),
            ...(exhausted ? { maxIterations: raised } : {})
          }
        : {})
    });
  };

  return (
    <form className={styles.form} aria-labelledby={headingId} onSubmit={submit} noValidate>
      <h3 id={headingId} className={styles.subtitle}>
        {copy.title}
      </h3>
      {kind === 'approve_evaluation' ? (
        <InlineNotice tone="info">
          Isto registra que você concorda com o que o Spock mediu. Não aprova o pull request e não faz o merge: isso é à
          parte, no painel do pull request, com a própria confirmação.
        </InlineNotice>
      ) : (
        <>
          {exhausted ? (
            <InlineNotice tone="warning" title="Limite de iterações atingido">
              Esta tarefa já passou de {maxIterations} tentativas. Assuma à mão ou suba o limite de propósito abaixo.
            </InlineNotice>
          ) : null}
          {analysis ? <AnalysisView analysis={analysis} /> : null}
        </>
      )}
      <InputField
        label="Motivo"
        helperText={`${copy.reasonHelp} Ao menos ${MIN} caracteres.`}
        multiline
        minRows={2}
        fullWidth
        value={reason}
        onChange={(event) => setReason(event.target.value)}
        disabled={busy}
        required
      />
      {closing ? (
        <>
          <InputField
            label="Problema"
            helperText="O que está errado, em uma frase."
            multiline
            minRows={2}
            fullWidth
            value={problem}
            onChange={(event) => setProblem(event.target.value)}
            disabled={busy}
            required
          />
          <InputField
            label="Resultado esperado"
            helperText="Como saberemos que ficou certo."
            multiline
            minRows={2}
            fullWidth
            value={expected}
            onChange={(event) => setExpected(event.target.value)}
            disabled={busy}
            required
          />
          <InputField
            label="Orientação para a correção (opcional)"
            multiline
            minRows={2}
            fullWidth
            value={guidance}
            onChange={(event) => setGuidance(event.target.value)}
            disabled={busy}
          />
          <InputField
            label="Onde a entrega diverge (opcional)"
            helperText="Um por linha: caminho de arquivo ou critério do ticket. Nunca cole o conteúdo, só a referência."
            multiline
            minRows={2}
            fullWidth
            value={evidence}
            onChange={(event) => setEvidence(event.target.value)}
            disabled={busy}
          />
          {exhausted ? (
            <InputField
              label="Novo limite de iterações"
              helperText={`De ${maxIterations + 1} a 10.`}
              type="number"
              value={limit}
              onChange={(event) => setLimit(event.target.value)}
              error={limitInvalid}
              disabled={busy}
            />
          ) : null}
        </>
      ) : null}
      <div className={styles.actions}>
        <Button type="button" variant="outlined" onClick={onCancel} disabled={busy}>
          Cancelar
        </Button>
        <Button
          type="submit"
          variant="contained"
          color={kind === 'reject' ? 'error' : 'primary'}
          disabled={busy || missing || limitInvalid}
        >
          {busy ? copy.busy : copy.submit}
        </Button>
      </div>
    </form>
  );
}
