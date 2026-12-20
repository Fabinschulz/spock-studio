import type { EngineClient } from '@/shared/api';
import { InputField } from '@/shared/components';
import { InlineNotice } from '@/shared/components/ui';
import type { TaskReadinessView } from '@/shared/schema';
import { Button, Modal } from '@mariliz/ui-kit';

import { specLine, ticketLine } from '../domain/labels';
import { useTicketRecord } from '../hooks/use-ticket-record';
import styles from './task-readiness.module.scss';

interface TicketRecordProps {
  client: EngineClient;
  projectId: string;
  taskKey: string;
  view: TaskReadinessView;
  onView: (view: TaskReadinessView) => void;
}

/**
 * Onde a prontidão da tarefa fica guardada e o botão que a leva ao ticket. A spec na branch é gravada pelo Spock quando o ambiente existe; o comentário no ticket só
 * sai quando a pessoa confirma o texto exato, uma vez por rodada.
 */
export function TicketRecord({ client, projectId, taskKey, view, onView }: TicketRecordProps) {
  const { phase, open, close, confirm } = useTicketRecord(client, projectId, taskKey, onView);
  const { spec, ticket } = view.record;
  const registered = ticket.state === 'registered';
  const canRegister = view.round !== null && ticket.available && !registered;
  const retry = ticket.state === 'failed' || ticket.state === 'sending';

  return (
    <section className={styles.record} aria-label="Onde a avaliação fica registrada">
      <h3 className={styles.recordTitle}>Onde fica registrado</h3>
      <p className={styles.muted}>
        O comentário no ticket é o registro que todos veem. A spec na branch é o registro de auditoria e viaja no pull
        request. A cópia desta máquina só acelera a leitura e se refaz a partir dos dois.
      </p>
      <ul className={styles.answers}>
        <li>{specLine(spec)}</li>
        <li>{ticketLine(ticket)}</li>
      </ul>
      {spec.state === 'refused' || spec.state === 'failed' ? (
        <InlineNotice tone="warning">{spec.reason}</InlineNotice>
      ) : null}
      {ticket.state === 'failed' || ticket.state === 'sending' ? (
        <InlineNotice tone="warning">{ticket.reason}</InlineNotice>
      ) : null}
      {canRegister ? (
        <div className={styles.actions}>
          <Button type="button" variant="outlined" onClick={open} disabled={phase.kind === 'loading'}>
            {retry ? 'Conferir e registrar de novo no ticket' : 'Registrar no ticket'}
          </Button>
        </div>
      ) : null}
      {phase.kind === 'done' ? (
        <p role="status" className={styles.muted}>
          Comentário registrado no ticket.
        </p>
      ) : null}
      {phase.kind === 'preview' || phase.kind === 'sending' || phase.kind === 'failed' ? (
        <Modal open onClose={close} title="Registrar no ticket" closeLabel="Fechar" sizeModal="medium">
          <div className={styles.dialog}>
            {phase.kind === 'failed' && !phase.preview ? (
              <InlineNotice tone="danger" role="alert" title="Não foi feito">
                {phase.message}
              </InlineNotice>
            ) : null}
            {'preview' in phase && phase.preview ? (
              <>
                <p className={styles.lead}>
                  {`Este é o comentário exato que o Spock deixa no ticket ${phase.preview.taskKey}${phase.preview.site ? ` (${phase.preview.site})` : ''}. Nada é enviado antes de você confirmar, e o Spock não repete o envio sozinho.`}
                </p>
                <InputField
                  label="Texto exato do comentário"
                  multiline
                  minRows={8}
                  maxRows={16}
                  fullWidth
                  value={phase.preview.text}
                  slotProps={{ input: { readOnly: true } }}
                />
                {phase.preview.alreadyRegistered ? (
                  <InlineNotice tone="info">
                    Esta rodada já está registrada no ticket. Uma rodada nova gera outro comentário.
                  </InlineNotice>
                ) : null}
                {phase.kind === 'failed' ? (
                  <InlineNotice tone="danger" role="alert" title="Não foi feito">
                    {phase.message}
                  </InlineNotice>
                ) : null}
              </>
            ) : null}
            <div className={styles.actions}>
              <Button type="button" variant="outlined" onClick={close} disabled={phase.kind === 'sending'}>
                Cancelar
              </Button>
              {phase.kind === 'preview' ? (
                <Button type="button" variant="contained" onClick={confirm} disabled={phase.preview.alreadyRegistered}>
                  Enviar comentário ao ticket
                </Button>
              ) : null}
              {phase.kind === 'sending' ? (
                <Button type="button" variant="contained" disabled>
                  Enviando…
                </Button>
              ) : null}
            </div>
          </div>
        </Modal>
      ) : null}
    </section>
  );
}
