import type { EngineClient } from '@/shared/api';
import { InlineNotice, StatusChip, type Tone } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { KnowledgeView, RepositoryFile, RepositoryPlan, RepositoryStatus } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import styles from '../../project-page.module.scss';
import {
  importRepositoryFiles,
  planRepositoryFile,
  publishRepositoryFile,
  unpublishRepositoryFile
} from '../../service/knowledge-registry-api';

export const FILE_STATES: Record<string, { label: string; hint: string; tone: Tone }> = {
  published: { label: 'Gravado', hint: 'O arquivo é o que o Spock gravou.', tone: 'success' },
  changed: { label: 'Editado', hint: 'Alguém mudou o arquivo depois de gravado.', tone: 'warning' },
  outdated: { label: 'Fora de uso', hint: 'O registro já não vale; o arquivo continua lá.', tone: 'warning' },
  new: { label: 'Novo', hint: 'Veio do repositório e ainda não é candidato aqui.', tone: 'info' },
  imported: { label: 'Já trazido', hint: 'Virou candidato neste computador.', tone: 'neutral' },
  invalid: { label: 'Inválido', hint: 'O arquivo não está no formato do Spock.', tone: 'danger' }
};

/**
 * Gravar um conhecimento válido em `.spock/knowledge/`, para ele viajar com o clone. Você vê o arquivo exato; o Spock grava
 * só esse conteúdo, não sobrescreve o que outra pessoa mudou e deixa de fora o que cita item de integração.
 */
export function PublishToRepository({
  client,
  projectId,
  entry,
  file,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  entry: KnowledgeView;
  file: RepositoryFile | undefined;
  onChange: () => void;
}) {
  const [plan, setPlan] = useState<RepositoryPlan | null>(null);
  const action = useAction(onChange);

  // O que veio de um arquivo do repositório já está lá: gravar de novo duplicaria com outro nome.
  if (entry.origin.source === 'repository') {
    return <p className={styles.meta}>Veio de um arquivo do repositório.</p>;
  }

  if (file?.state === 'published' || file?.state === 'changed') {
    const edited = file.state === 'changed';
    return (
      <div className={styles.meta}>
        <p>
          {edited ? 'Gravado no repositório e editado depois:' : 'Gravado no repositório:'}{' '}
          <span className={styles.mono}>{file.path}</span>
        </p>
        {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
        {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
        {edited ? null : (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={action.busy}
            onClick={() =>
              void action.run(
                () => unpublishRepositoryFile(client, projectId, entry.id),
                'Não foi possível retirar o arquivo.',
                { success: (path) => `${path} foi apagado. O conhecimento continua válido aqui.` }
              )
            }
          >
            {`Retirar ${entry.title} do repositório`}
          </Button>
        )}
      </div>
    );
  }

  const preview = () =>
    action.run(
      async () => setPlan(await planRepositoryFile(client, projectId, entry.id)),
      'Não foi possível montar o arquivo.'
    );

  const publish = async () => {
    if (!plan) return;
    const ok = await action.run(
      () => publishRepositoryFile(client, projectId, entry.id, plan.sha256),
      'Não foi possível gravar no repositório.',
      { success: (done) => `${done.path} foi gravado. Falta commitar o arquivo no git.` }
    );
    if (ok) setPlan(null);
  };

  if (!plan) {
    return (
      <div className={styles.meta}>
        {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
        {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
        <Button type="button" variant="outlined" size="small" disabled={action.busy} onClick={() => void preview()}>
          {`Gravar ${entry.title} no repositório`}
        </Button>
      </div>
    );
  }

  const blocked = plan.findings.length > 0 || plan.placement === 'conflict';
  return (
    <div className={styles.form} role="group" aria-label={`Gravar ${entry.title} no repositório`}>
      <p className={styles.meta}>
        Este é o arquivo que o Spock grava em <span className={styles.mono}>{plan.path}</span>. Ele vai para o git
        quando você o commitar.
      </p>
      <pre className={styles.mono} aria-label="Conteúdo do arquivo">
        {plan.content}
      </pre>
      {plan.findings.length > 0 ? (
        <InlineNotice tone="warning">
          <span>Este conhecimento fica fora do repositório:</span>
          <ul className={styles.plainList} aria-label="Achados da conferência">
            {plan.findings.map((finding, index) => (
              <li key={`${finding.code}-${finding.match ?? index}`}>
                {finding.message}
                {finding.match ? <span className={styles.mono}> “{finding.match}”</span> : null}
              </li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
      {plan.placement === 'conflict' ? (
        <InlineNotice tone="warning">
          Já existe um arquivo com outro conteúdo neste caminho. O Spock não sobrescreve o que outra pessoa mudou.
        </InlineNotice>
      ) : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      <div className={styles.rowActions}>
        <Button
          type="button"
          variant="contained"
          size="small"
          disabled={action.busy || blocked}
          onClick={() => void publish()}
        >
          {action.busy ? 'Gravando…' : 'Gravar o arquivo'}
        </Button>
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          size="small"
          disabled={action.busy}
          onClick={() => setPlan(null)}
        >
          Cancelar
        </Button>
      </div>
    </div>
  );
}

/** O que há na pasta do repositório e o caminho de volta: arquivos novos viram candidatos, que só valem depois de aprovados. */
export function RepositoryFolder({
  client,
  projectId,
  status,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  status: RepositoryStatus;
  onChange: () => void;
}) {
  const action = useAction(onChange);
  const fresh = status.files.filter((file) => file.state === 'new').length;
  if (status.files.length === 0) return null;

  return (
    <>
      <h3 className={styles.subsection}>No repositório</h3>
      <p className={styles.meta}>
        Arquivos de <span className={styles.mono}>{status.folder}</span>. O que chega de um clone vira candidato aqui:
        só vale depois que você aprovar.
      </p>
      <ul className={styles.rows} aria-label="Arquivos de conhecimento no repositório">
        {status.files.map((file) => {
          const state = FILE_STATES[file.state] ?? { label: file.state, hint: '', tone: 'neutral' as Tone };
          return (
            <li key={file.path} className={styles.row}>
              <span className={styles.mono}>{file.path}</span> <StatusChip tone={state.tone}>{state.label}</StatusChip>
              <p className={styles.meta}>
                {file.title ? `${file.title}. ` : ''}
                {file.reason ?? state.hint}
              </p>
            </li>
          );
        })}
      </ul>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {fresh > 0 ? (
        <div className={styles.rowActions}>
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={action.busy}
            onClick={() =>
              void action.run(() => importRepositoryFiles(client, projectId), 'Não foi possível trazer os arquivos.', {
                success: (result) => importSummary(result.proposed.length, result.skipped)
              })
            }
          >
            {fresh === 1 ? 'Trazer 1 arquivo novo como candidato' : `Trazer ${fresh} arquivos novos como candidatos`}
          </Button>
        </div>
      ) : null}
    </>
  );
}

function importSummary(proposed: number, skipped: { path: string; reason: string }[]): string {
  const brought = proposed === 1 ? '1 candidato novo' : `${proposed} candidatos novos`;
  if (skipped.length === 0) return `${brought}, esperando a sua decisão.`;
  const reasons = skipped.map((item) => `${item.path}: ${item.reason}`).join(' ');
  return `${brought}. Ficaram de fora: ${reasons}`;
}
