import type { EngineClient } from '@/shared/api';
import { InlineNotice, SurfaceCard } from '@/shared/components/ui';
import type { PrAction, PrResult } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId, useState } from 'react';

import { ACTION_COPY } from '../domain/labels';
import { PrActionDialog, type PrActionTarget } from './pr-action-dialog';
import styles from './pr-actions.module.scss';

interface CommonProps {
  client: EngineClient;
  projectId: string;
  integrationId?: string;
  /** A tarefa do ciclo; sem ela o motor procura a que tem a branch do pull request. */
  taskId?: string | null;
  /** O provedor aceitou uma ação: quem monta recarrega o que mostra. */
  onDone?: (result: PrResult) => void;
}

interface PullRequestActionsProps extends CommonProps {
  number: number;
  /** O título e a descrição que o provedor tem agora, para editar a partir deles. */
  title: string;
  text: string;
}

const ON_PULL_REQUEST: readonly PrAction[] = ['update', 'comment', 'approve', 'request_changes'];

/**
 * As ações da pessoa sobre um pull request que já existe. São três coisas diferentes e cada uma tem a própria confirmação: aprovar a avaliação do Spock
 * (outro painel), aprovar o pull request no provedor e mesclar. O merge fica separado dos demais e nunca vem encadeado a uma aprovação.
 */
export function PullRequestActions({
  client,
  projectId,
  integrationId,
  taskId,
  number,
  title,
  text,
  onDone
}: PullRequestActionsProps) {
  const headingId = useId();
  const [open, setOpen] = useState<PrAction | null>(null);
  const [done, setDone] = useState<string | null>(null);

  const target: PrActionTarget = { number, integrationId, taskId, title, text };

  return (
    <SurfaceCard as="section" aria-labelledby={headingId} className={styles.panel}>
      <h3 id={headingId} className={styles.sectionTitle}>
        Ações no provedor
      </h3>
      <InlineNotice tone="info">
        Estas ações escrevem no provedor Git, só quando você pede e confirma, uma por vez. Aprovar o pull request aqui
        não aprova a avaliação do Spock (isso é a sua decisão sobre a entrega) e não faz o merge: mesclar é outra ação,
        com a própria confirmação.
      </InlineNotice>
      <div className={styles.bar}>
        <div className={styles.group} role="group" aria-label="Escrever no pull request">
          {ON_PULL_REQUEST.map((action) => (
            <Button key={action} variant="outlined" size="small" onClick={() => setOpen(action)}>
              {ACTION_COPY[action].open}
            </Button>
          ))}
        </div>
        <div className={styles.group} role="group" aria-label="Mesclar">
          <Button variant="outlined" color="error" size="small" onClick={() => setOpen('merge')}>
            {ACTION_COPY.merge.open}
          </Button>
        </div>
      </div>
      {done ? (
        <InlineNotice tone="success" role="status">
          {done}
        </InlineNotice>
      ) : null}
      {open ? (
        <PrActionDialog
          key={open}
          client={client}
          projectId={projectId}
          action={open}
          target={target}
          onClose={() => setOpen(null)}
          onDone={(result) => {
            setDone(`Feito no provedor: ${ACTION_COPY[result.action].open.toLowerCase()} (#${result.number}).`);
            onDone?.(result);
          }}
        />
      ) : null}
    </SurfaceCard>
  );
}

interface CreatePullRequestProps extends CommonProps {
  /** A branch da tarefa, de onde sai o pull request. */
  head: string;
  /** A branch de destino que o Spock já conhece (a base do ambiente da tarefa); a pessoa pode escolher outra no diálogo. */
  base?: string;
}

/**
 * Cria o pull request da branch da tarefa, para a base escolhida no diálogo (por padrão a do ambiente da tarefa). O texto vem de um rascunho do
 * Spock, e nada vai ao provedor antes da confirmação.
 */
export function CreatePullRequestAction({
  client,
  projectId,
  integrationId,
  taskId,
  head,
  base,
  onDone
}: CreatePullRequestProps) {
  const [open, setOpen] = useState(false);
  const [done, setDone] = useState<string | null>(null);

  return (
    <>
      <div className={styles.bar}>
        <Button variant="outlined" size="small" onClick={() => setOpen(true)}>
          {ACTION_COPY.create.open}
        </Button>
        <span className={styles.meta}>
          Cria o pull request de <span className={styles.mono}>{head}</span>
          {base ? (
            <>
              {' '}
              para <span className={styles.mono}>{base}</span>
            </>
          ) : null}{' '}
          no provedor, só depois da sua confirmação. Você escolhe a branch de destino na revisão.
        </span>
      </div>
      {done ? (
        <InlineNotice tone="success" role="status">
          {done}
        </InlineNotice>
      ) : null}
      {open ? (
        <PrActionDialog
          client={client}
          projectId={projectId}
          action="create"
          target={{ integrationId, taskId, head, base }}
          onClose={() => setOpen(false)}
          onDone={(result) => {
            setDone(`Pull request #${result.number} criado no provedor.`);
            onDone?.(result);
          }}
        />
      ) : null}
    </>
  );
}
