import { InputField } from '@/shared/components';
import type { EngineClient } from '@/shared/api';
import { InlineNotice } from '@/shared/components/ui';
import type { PrAction, PrMergeMethod, PrResult } from '@/shared/schema';
import { Button, Checkbox, Modal } from '@mariliz/ui-kit';
import { useEffect, useRef, useState } from 'react';

import { ACTION_COPY, MERGE_METHOD_LABEL, cycleText, outcomeText } from '../domain/labels';
import { usePrActionFlow } from '../hooks/use-pr-action-flow';
import type { PrPrepareInput } from '../service/pr-actions-api';
import { ProposalReview } from './pr-review';
import styles from './pr-actions.module.scss';

export interface PrActionTarget {
  /** O pull request que já existe; ausente só ao criar. */
  number?: number;
  integrationId?: string;
  taskId?: string | null;
  /** Ao criar: a branch de origem e a de destino que o Spock já conhece (a base do ambiente da tarefa); a pessoa pode trocar a de destino. */
  head?: string;
  base?: string;
  /** Ao atualizar: o título e a descrição que o provedor tem agora. */
  title?: string;
  text?: string;
}

interface PrActionDialogProps {
  client: EngineClient;
  projectId: string;
  action: PrAction;
  target: PrActionTarget;
  onClose: () => void;
  /** O provedor aceitou: quem monta o diálogo recarrega o que mostra. */
  onDone?: (result: PrResult) => void;
}

/**
 * Uma ação no provedor em duas etapas, sempre com a confirmação da pessoa. Primeiro o Spock revisa (nada é enviado) e mostra o texto exato, as
 * pré-condições e o efeito; só então o botão da ação escreve no provedor. Mudar qualquer texto invalida a revisão: é preciso revisar de novo.
 * O merge tem o próprio aviso e uma caixa de ciência separada, e nunca vem junto de uma aprovação.
 */
export function PrActionDialog({ client, projectId, action, target, onClose, onDone }: PrActionDialogProps) {
  const copy = ACTION_COPY[action];
  const { phase, prepare, confirm, close } = usePrActionFlow(client, projectId, onDone);
  // `null` é "a pessoa ainda não mexeu": o campo mostra o rascunho do Spock (criar) e, ao atualizar, o que o provedor já tem. Aprovar não herda a descrição do PR.
  const [titleEdit, setTitleEdit] = useState<string | null>(null);
  const [textEdit, setTextEdit] = useState<string | null>(null);
  const [draft, setDraft] = useState(false);
  // `null`: a pessoa ainda não mexeu e vale a base que o Spock conhece. Em branco, o motor usa a branch padrão do repositório.
  const [baseEdit, setBaseEdit] = useState<string | null>(null);
  // A revisão vale para o conteúdo que a pessoa viu: qualquer mudança feita por ela depois a invalida. O rascunho que o Spock preenche não conta.
  const [edited, setEdited] = useState(false);
  const [method, setMethod] = useState<PrMergeMethod | null>(null);
  const [acknowledged, setAcknowledged] = useState(false);
  const seeded = useRef(false);

  const proposal =
    phase.kind === 'review' || phase.kind === 'confirming'
      ? phase.proposal
      : phase.kind === 'failed'
        ? phase.proposal
        : null;
  const drafted = action === 'create' && proposal?.generated ? proposal.content : null;
  const title = titleEdit ?? drafted?.title ?? (action === 'update' ? (target.title ?? '') : '');
  const text = textEdit ?? drafted?.text ?? (action === 'update' ? (target.text ?? '') : '');
  const base = (baseEdit ?? target.base ?? '').trim();

  const input = (override?: { method?: PrMergeMethod }): PrPrepareInput => ({
    action,
    ...(target.number === undefined ? {} : { number: target.number }),
    ...(target.integrationId ? { integrationId: target.integrationId } : {}),
    ...(target.taskId ? { taskId: target.taskId } : {}),
    ...(action === 'create'
      ? {
          ...(target.head ? { head: target.head } : {}),
          ...(base ? { base } : {}),
          draft
        }
      : {}),
    ...((action === 'create' || action === 'update') && title.trim() ? { title: title.trim() } : {}),
    ...(action !== 'merge' && text.trim() ? { body: text.trim() } : {}),
    ...(action === 'merge' && (override?.method ?? method) ? { mergeMethod: override?.method ?? method! } : {})
  });

  // As ações sem texto próprio (e criar e atualizar, que partem de um rascunho) já abrem revisadas: a pessoa vê antes de qualquer botão.
  useEffect(() => {
    if (seeded.current || !copy.prepareOnOpen) return;
    seeded.current = true;
    void prepare(input());
    // Só na abertura: depois, cada revisão é pedida pela pessoa.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const dirty = edited && (phase.kind === 'review' || phase.kind === 'confirming');
  const busy = phase.kind === 'preparing' || phase.kind === 'confirming';
  const editable =
    action !== 'merge' && (copy.needsText || action === 'create' || action === 'update' || action === 'approve');
  const missingText = copy.needsText && text.trim().length === 0;
  const canReview = !busy && !missingText;
  const reviewing = phase.kind === 'review' || phase.kind === 'confirming';

  const handleClose = () => {
    if (phase.kind === 'confirming') return;
    close();
    onClose();
  };

  const review = () => {
    setEdited(false);
    void prepare(input());
  };
  const changeMethod = (next: PrMergeMethod) => {
    setMethod(next);
    setAcknowledged(false);
    void prepare(input({ method: next }));
  };

  const confirmDisabled =
    phase.kind !== 'review' || !phase.proposal.canConfirm || dirty || (action === 'merge' && !acknowledged);

  return (
    <Modal open onClose={handleClose} title={copy.title} closeLabel="Fechar" sizeModal="medium">
      <div className={styles.dialog}>
        {phase.kind === 'done' ? (
          <>
            <InlineNotice tone="success" role="status">
              {outcomeText(phase.result)}
            </InlineNotice>
            {cycleText(phase.result) ? <p className={styles.meta}>{cycleText(phase.result)}</p> : null}
            <div className={styles.actions}>
              <Button variant="contained" onClick={handleClose}>
                Fechar
              </Button>
            </div>
          </>
        ) : (
          <>
            <InlineNotice tone={action === 'merge' ? 'warning' : 'info'} title="O que esta ação é">
              {copy.distinction}
            </InlineNotice>

            {editable ? (
              <div className={styles.form}>
                {action === 'create' ? (
                  <InputField
                    label="Branch de destino (base)"
                    fullWidth
                    value={baseEdit ?? target.base ?? ''}
                    onChange={(event) => {
                      setBaseEdit(event.target.value);
                      setEdited(true);
                    }}
                    disabled={busy}
                    helperText="O pull request pede a mescla de uma branch nesta. Em branco, usa a branch padrão do repositório; a revisão confere se ela existe no provedor."
                  />
                ) : null}
                {action === 'create' || action === 'update' ? (
                  <InputField
                    label="Título"
                    fullWidth
                    value={title}
                    onChange={(event) => {
                      setTitleEdit(event.target.value);
                      setEdited(true);
                    }}
                    disabled={busy}
                    helperText={action === 'create' ? 'Em branco, o Spock propõe um título.' : undefined}
                  />
                ) : null}
                <InputField
                  label={copy.textLabel}
                  helperText={copy.textHelp}
                  multiline
                  minRows={action === 'comment' || action === 'request_changes' ? 3 : 5}
                  fullWidth
                  value={text}
                  onChange={(event) => {
                    setTextEdit(event.target.value);
                    setEdited(true);
                  }}
                  disabled={busy}
                  required={copy.needsText}
                />
                {action === 'create' ? (
                  <Checkbox
                    label="Criar como rascunho (draft)"
                    checked={draft}
                    disabled={busy}
                    onChange={(_, checked) => {
                      setDraft(checked);
                      setEdited(true);
                    }}
                  />
                ) : null}
              </div>
            ) : null}

            {phase.kind === 'preparing' ? (
              <p role="status" className={styles.meta}>
                Revisando com o provedor… nada é enviado ainda.
              </p>
            ) : null}

            {proposal && phase.kind !== 'failed' ? <ProposalReview proposal={proposal} /> : null}

            {action === 'merge' && proposal?.mergeSummary && reviewing ? (
              <fieldset className={styles.methods} disabled={busy}>
                <legend>Como mesclar</legend>
                {proposal.mergeSummary.allowedMethods.map((option) => (
                  <label key={option}>
                    <input
                      type="radio"
                      name="merge-method"
                      value={option}
                      checked={(method ?? proposal.mergeSummary?.method) === option}
                      onChange={() => changeMethod(option)}
                    />{' '}
                    {MERGE_METHOD_LABEL[option]}
                  </label>
                ))}
              </fieldset>
            ) : null}

            {action === 'merge' && reviewing ? (
              <Checkbox
                label="Entendo que isto mescla o código na branch de destino e que o Spock não desfaz o merge."
                checked={acknowledged}
                disabled={busy}
                onChange={(_, checked) => setAcknowledged(checked)}
              />
            ) : null}

            {dirty ? (
              <InlineNotice tone="warning" role="status">
                Você mudou o conteúdo depois da revisão. Revise de novo para poder confirmar.
              </InlineNotice>
            ) : null}
            {phase.kind === 'review' && !phase.proposal.canConfirm ? (
              <InlineNotice tone="warning" role="status">
                Há pré-condições pendentes ou bloqueadas, então não é possível confirmar. Resolva no provedor e revise
                de novo.
              </InlineNotice>
            ) : null}
            {phase.kind === 'failed' ? (
              <InlineNotice tone="danger" role="alert" title="Não foi feito">
                {phase.message}
                {phase.proposal
                  ? ' Nada mais foi enviado: a confirmação desta revisão não vale mais.'
                  : ' Nada foi enviado ao provedor.'}
              </InlineNotice>
            ) : null}

            <div className={styles.actions}>
              <Button variant="outlined" onClick={handleClose} disabled={phase.kind === 'confirming'}>
                Cancelar
              </Button>
              {phase.kind === 'failed' ? (
                <Button variant="contained" onClick={review} disabled={!canReview}>
                  Revisar de novo
                </Button>
              ) : null}
              {phase.kind === 'form' || (reviewing && (dirty || !phase.proposal.canConfirm)) ? (
                <Button variant={reviewing ? 'outlined' : 'contained'} onClick={review} disabled={!canReview}>
                  {reviewing ? 'Revisar de novo' : 'Revisar antes de enviar'}
                </Button>
              ) : null}
              {reviewing ? (
                <Button
                  variant="contained"
                  color={copy.tone}
                  onClick={() => void confirm()}
                  disabled={confirmDisabled || busy}
                >
                  {phase.kind === 'confirming' ? copy.busy : copy.confirm}
                </Button>
              ) : null}
            </div>
          </>
        )}
      </div>
    </Modal>
  );
}
