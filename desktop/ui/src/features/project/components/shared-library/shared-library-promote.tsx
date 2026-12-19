import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField } from '@/shared/components';
import { useAction, useAsyncResource } from '@/shared/hooks';
import type { KnowledgeView, SharedFinding } from '@/shared/schema';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import styles from '../../project-page.module.scss';
import {
  checkSharedDraft,
  promoteKnowledge,
  readSharedConsumption,
  type SharedDraft
} from '../../service/knowledge-registry-api';

export const FIELD_LABELS: Record<string, string> = {
  title: 'Título',
  whatIs: 'O que é',
  problem: 'Problema que resolve',
  whenToUse: 'Quando usar',
  whenToAvoid: 'Quando evitar',
  technologies: 'Tecnologias'
};

const TEXT_FIELDS = ['whatIs', 'problem', 'whenToUse', 'whenToAvoid'] as const;

/**
 * A versão geral de um conhecimento aprovado: você escreve o texto sem nada do projeto, o Spock confere sem modelo
 * (segredo, nome do projeto, arquivos, blocos de código, stack) e só então ele entra na biblioteca.
 */
export function PromoteToLibrary({
  client,
  projectId,
  entry,
  onPromoted
}: {
  client: EngineClient;
  projectId: string;
  entry: KnowledgeView;
  onPromoted: () => void;
}) {
  const [open, setOpen] = useState(false);
  if (entry.shareable) {
    return <p className={styles.meta}>Já tem uma versão geral na biblioteca compartilhada.</p>;
  }

  return open ? (
    <PromoteForm
      client={client}
      projectId={projectId}
      entry={entry}
      onPromoted={onPromoted}
      onClose={() => setOpen(false)}
    />
  ) : (
    <div className={styles.meta}>
      <Button type="button" variant="outlined" size="small" onClick={() => setOpen(true)}>
        {`Promover ${entry.title} para a biblioteca`}
      </Button>
    </div>
  );
}

function PromoteForm({
  client,
  projectId,
  entry,
  onPromoted,
  onClose
}: {
  client: EngineClient;
  projectId: string;
  entry: KnowledgeView;
  onPromoted: () => void;
  onClose: () => void;
}) {
  const stacks = useAsyncResource(useCallback(() => readSharedConsumption(client, projectId), [client, projectId]));
  const [draft, setDraft] = useState<SharedDraft>({
    title: entry.title,
    whatIs: '',
    problem: '',
    whenToUse: '',
    whenToAvoid: '',
    technologies: []
  });
  const [findings, setFindings] = useState<SharedFinding[]>([]);
  const action = useAction(onPromoted);
  const available = stacks.status === 'ready' ? stacks.value.stacks : [];

  const toggle = (id: string, on: boolean) =>
    setDraft({
      ...draft,
      technologies: on ? [...draft.technologies, id] : draft.technologies.filter((item) => item !== id)
    });

  const check = () =>
    action.run(
      async () => setFindings(await checkSharedDraft(client, projectId, entry.id, draft)),
      'Não foi possível conferir o texto.'
    );

  const promote = async () => {
    // A conferência barrar não é falha da ação: o formulário fica aberto com os achados.
    const outcome = { promoted: false };
    const ok = await action.run(
      async () => {
        const found = await checkSharedDraft(client, projectId, entry.id, draft);
        setFindings(found);
        if (found.length > 0) return;
        await promoteKnowledge(client, projectId, entry.id, draft);
        outcome.promoted = true;
      },
      'Não foi possível promover o conhecimento.',
      { success: () => (outcome.promoted ? `${entry.title} agora está na biblioteca compartilhada.` : null) }
    );
    if (ok && outcome.promoted) onClose();
  };

  return (
    <form
      className={styles.form}
      aria-label={`Promover ${entry.title}`}
      onSubmit={(event) => {
        event.preventDefault();
        void promote();
      }}
    >
      <p className={styles.meta}>
        Texto do projeto, para você generalizar: <em>{entry.text}</em>
      </p>
      <InputField
        label="Título geral"
        fullWidth
        value={draft.title}
        onChange={(event) => setDraft({ ...draft, title: event.target.value })}
      />
      {TEXT_FIELDS.map((field) => (
        <InputField
          key={field}
          label={FIELD_LABELS[field]}
          multiline
          minRows={2}
          fullWidth
          value={draft[field]}
          onChange={(event) => setDraft({ ...draft, [field]: event.target.value })}
        />
      ))}
      <fieldset className={styles.formSection}>
        <legend className={styles.formSectionTitle}>Tecnologias a que vale</legend>
        {available.length === 0 ? (
          <p className={styles.meta}>
            O perfil deste projeto ainda não lista tecnologias. Analise o projeto na página de perfil para declarar a
            stack.
          </p>
        ) : (
          available.map((id) => (
            <Checkbox
              key={id}
              label={id}
              checked={draft.technologies.includes(id)}
              onChange={(_, next) => toggle(id, next)}
            />
          ))
        )}
      </fieldset>
      {findings.length > 0 ? (
        <InlineNotice tone="warning">
          <span>A conferência barrou o texto. Corrija e confira de novo:</span>
          <ul className={styles.plainList} aria-label="Achados da conferência">
            {findings.map((finding, index) => (
              <li key={`${finding.code}-${finding.field}-${finding.match ?? index}`}>
                {FIELD_LABELS[finding.field] ?? finding.field}: {finding.message}
                {finding.match ? <span className={styles.mono}> “{finding.match}”</span> : null}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <div className={styles.rowActions}>
        <Button type="button" variant="outlined" size="small" disabled={action.busy} onClick={() => void check()}>
          Conferir o texto
        </Button>
        <Button type="submit" variant="contained" size="small" disabled={action.busy}>
          {action.busy ? 'Conferindo…' : 'Promover'}
        </Button>
        <Button type="button" variant="outlined" color="inherit" size="small" disabled={action.busy} onClick={onClose}>
          Cancelar
        </Button>
      </div>
    </form>
  );
}
