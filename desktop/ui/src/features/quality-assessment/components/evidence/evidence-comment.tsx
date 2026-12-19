import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { EvidenceComment } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { COMMENT_MAX_LENGTH } from '../../domain/package';
import { saveEvidenceComment } from '../../service/assessment-api';
import styles from './evidence.module.scss';
import commonStyles from '../common/common.module.scss';

interface EvidenceCommentBoxProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  scenarioId: string;
  stepIndex: number;
  existing: EvidenceComment | null;
  onSaved: (comments: EvidenceComment[]) => void;
}

/**
 * O comentário da pessoa sobre o que a evidência deste passo mostra. Fica só neste computador, vai no pacote e passa pela redação do motor:
 * uma senha colada por engano não é guardada. Quem troca de passo recomeça do texto gravado (a tela me dá uma `key` por passo).
 */
export function EvidenceCommentBox({
  client,
  projectId,
  assessmentId,
  scenarioId,
  stepIndex,
  existing,
  onSaved
}: EvidenceCommentBoxProps) {
  const saved = existing?.text ?? '';
  const [draft, setDraft] = useState(saved);
  const action = useAction(() => undefined);
  const tooLong = draft.length > COMMENT_MAX_LENGTH;

  const save = (text: string) =>
    void action.run(
      async () => {
        const result = await saveEvidenceComment(client, projectId, assessmentId, scenarioId, stepIndex, text);
        onSaved(result.comments);
        setDraft(
          result.comments.find((item) => item.scenarioId === scenarioId && item.stepIndex === stepIndex)?.text ?? ''
        );
        return result;
      },
      'Não foi possível gravar o comentário.',
      {
        success: (result) =>
          text.trim().length === 0
            ? 'Comentário removido.'
            : result.redacted
              ? 'Comentário gravado. O valor da credencial de teste que estava no texto foi coberto.'
              : 'Comentário gravado.'
      }
    );

  return (
    <div className={styles.evidenceComment}>
      <InputField
        label={`Comentário sobre o passo ${stepIndex + 1}`}
        fullWidth
        multiline
        minRows={2}
        value={draft}
        error={tooLong}
        helperText={
          tooLong
            ? `O comentário passa de ${COMMENT_MAX_LENGTH} caracteres.`
            : `${draft.length} de ${COMMENT_MAX_LENGTH}. Fica só neste computador e vai no pacote.`
        }
        onChange={(event) => setDraft(event.target.value)}
      />
      <div className={commonStyles.actions}>
        <Button
          type="button"
          size="small"
          disabled={action.busy || tooLong || draft.trim() === saved.trim() || draft.trim().length === 0}
          onClick={() => save(draft)}
        >
          Salvar comentário
        </Button>
        {existing ? (
          <Button type="button" size="small" variant="outlined" disabled={action.busy} onClick={() => save('')}>
            Remover comentário
          </Button>
        ) : null}
      </div>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
    </div>
  );
}
