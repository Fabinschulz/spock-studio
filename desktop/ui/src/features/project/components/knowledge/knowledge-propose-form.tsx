import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField, SelectInput } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import styles from '../../project-page.module.scss';
import { proposeKnowledge } from '../../service/knowledge-registry-api';
import { KIND_OPTIONS } from '../../domain/knowledge-registry-labels';

const EMPTY = { kind: 'pattern', title: '', text: '', anchors: '' };

/** A pessoa registra um candidato à mão; as ferramentas do agente vão propor pelo mesmo caminho e sempre como candidato. */
export function KnowledgeProposeForm({
  client,
  projectId,
  onProposed
}: {
  client: EngineClient;
  projectId: string;
  onProposed: () => void;
}) {
  const [open, setOpen] = useState(false);
  const [form, setForm] = useState(EMPTY);
  const action = useAction(onProposed);
  const anchors = form.anchors
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean);
  const ready = form.title.trim() !== '' && form.text.trim() !== '' && anchors.length > 0;

  const submit = async () => {
    const done = await action.run(
      () => proposeKnowledge(client, projectId, { kind: form.kind, title: form.title, text: form.text, anchors }),
      'Não foi possível registrar o candidato.',
      { success: () => 'Candidato registrado. Ele só entra no contexto depois que você aprovar.' }
    );
    if (done) {
      setForm(EMPTY);
      setOpen(false);
    }
  };

  if (!open) {
    return (
      <div>
        <Button type="button" variant="outlined" size="small" onClick={() => setOpen(true)}>
          Registrar um conhecimento
        </Button>
        {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      </div>
    );
  }

  return (
    <form
      className={styles.form}
      aria-label="Registrar um conhecimento"
      onSubmit={(event) => {
        event.preventDefault();
        void submit();
      }}
    >
      <SelectInput
        label="Tipo"
        fullWidth
        value={form.kind}
        onChange={(event) => setForm({ ...form, kind: String(event.target.value) })}
        options={KIND_OPTIONS}
      />
      <InputField
        label="Título"
        fullWidth
        value={form.title}
        onChange={(event) => setForm({ ...form, title: event.target.value })}
      />
      <InputField
        label="O que vale para este projeto"
        multiline
        minRows={3}
        fullWidth
        value={form.text}
        onChange={(event) => setForm({ ...form, text: event.target.value })}
      />
      <InputField
        label="Arquivos ou pastas a que se refere (um por linha)"
        multiline
        minRows={2}
        fullWidth
        value={form.anchors}
        onChange={(event) => setForm({ ...form, anchors: event.target.value })}
      />
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <div className={styles.rowActions}>
        <Button type="submit" variant="contained" size="small" disabled={!ready || action.busy}>
          {action.busy ? 'Registrando…' : 'Registrar candidato'}
        </Button>
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          disabled={action.busy}
          onClick={() => setOpen(false)}
        >
          Cancelar
        </Button>
      </div>
    </form>
  );
}
