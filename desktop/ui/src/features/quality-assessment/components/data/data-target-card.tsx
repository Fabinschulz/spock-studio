import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField, PageSection, SelectInput, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { TestDataView } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import { DEFAULT_ISOLATION, ISOLATION_OPTIONS, isWritableEngine, isolationLabel } from '../../domain/data-labels';
import { useConnections } from '../../hooks/use-data';
import { discardWriteCredentials, markTarget, setWriteCredentials, unmarkTarget } from '../../service/data-api';
import styles from '../common/common.module.scss';

interface DataTargetCardProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  data: TestDataView;
  closed: boolean;
  onChanged: () => void;
}

const noSpell = { spellCheck: false } as const;

/**
 * O banco de teste. O Spock só escreve num banco que a pessoa marcou aqui, e diz como os dados de teste ficam separados
 * dos demais: um banco, um schema, um tenant, ou nada. Não há como confirmar que o banco é de teste; vale o que a pessoa
 * marcou.
 */
export function DataTargetCard({ client, projectId, assessmentId, data, closed, onChanged }: DataTargetCardProps) {
  const action = useAction(onChanged);
  const connections = useConnections(client, projectId);
  const [connectionId, setConnectionId] = useState('');
  const [isolation, setIsolation] = useState(DEFAULT_ISOLATION);
  const [note, setNote] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const { target } = data;
  const available = connections.status === 'ready' ? connections.value : [];
  const writable = available.filter((item) => isWritableEngine(item.engine));
  const options = writable.map((item) => ({ label: `${item.id} (${item.engine})`, value: item.id }));
  const ready = connectionId !== '' && confirmed;

  const mark = async (event: FormEvent) => {
    event.preventDefault();
    if (!ready) return;
    const marked = await action.run(
      () => markTarget(client, projectId, assessmentId, { connectionId, isolation, note }),
      'Não foi possível marcar o banco de teste.',
      { success: () => 'Banco marcado como de teste.' }
    );
    if (marked) setConfirmed(false);
  };

  return (
    <PageSection
      title="Banco de teste"
      action={
        target ? (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={action.busy || closed || data.cleanable > 0}
            onClick={() =>
              void action.run(
                () => unmarkTarget(client, projectId, assessmentId),
                'Não foi possível desmarcar o banco.',
                {
                  success: () => 'Banco desmarcado.'
                }
              )
            }
          >
            Desmarcar
          </Button>
        ) : null
      }
    >
      <p className={styles.muted}>
        A primeira escolha continua sendo criar o dado pela própria aplicação, num passo de preparação do cenário. A
        escrita direta é para quando isso não dá: o Spock só insere linhas num banco que você marcar aqui, só depois da
        sua aprovação, e depois apaga só o que criou.
      </p>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {data.cleanable > 0 ? (
        <InlineNotice tone="warning">
          Há linhas criadas pelo Spock que ainda não foram apagadas. Apague-as no inventário antes de mudar ou desmarcar
          o banco.
        </InlineNotice>
      ) : null}

      {target ? (
        <>
          <dl className={styles.facts}>
            <dt>Conexão</dt>
            <dd className={styles.mono}>{`${target.connectionId}${data.engine ? ` (${data.engine})` : ''}`}</dd>
            <dt>Separação</dt>
            <dd>{isolationLabel(target.isolation)}</dd>
            {target.note ? (
              <>
                <dt>Descrição</dt>
                <dd>{target.note}</dd>
              </>
            ) : null}
            <dt>Marcado</dt>
            <dd>{formatEngineDate(target.markedAt)}</dd>
          </dl>
          {data.isolationStatement ? (
            <InlineNotice tone={target.isolation === 'shared' ? 'warning' : 'info'}>
              {data.isolationStatement}
            </InlineNotice>
          ) : null}
        </>
      ) : (
        <form className={styles.fields} onSubmit={(event) => void mark(event)} aria-label="Marcar o banco de teste">
          {connections.status === 'error' ? (
            <InlineNotice tone="danger">Não foi possível ler as conexões de banco do projeto.</InlineNotice>
          ) : null}
          {connections.status === 'ready' && available.length === 0 ? (
            <InlineNotice tone="info">
              Este projeto não tem conexão de banco. Cadastre uma na área Banco de dados e volte aqui.
            </InlineNotice>
          ) : null}
          {connections.status === 'ready' && available.length > writable.length ? (
            <p className={styles.muted}>
              O Spock só escreve dados de teste em SQLite e PostgreSQL. As conexões de outros bancos não aparecem aqui:
              nelas, crie o dado pela própria aplicação, num passo de preparação do cenário.
            </p>
          ) : null}
          <SelectInput
            label="Conexão do banco de teste"
            fullWidth
            value={connectionId}
            disabled={closed || options.length === 0}
            onChange={(event) => setConnectionId(String(event.target.value))}
            options={options}
          />
          <SelectInput
            label="Como os dados de teste ficam separados dos demais"
            fullWidth
            value={isolation}
            disabled={closed}
            onChange={(event) => setIsolation(String(event.target.value))}
            options={ISOLATION_OPTIONS.map((item) => ({ label: item.label, value: item.value }))}
          />
          <InputField
            label="Nome do banco, schema ou tenant de teste (opcional)"
            fullWidth
            value={note}
            disabled={closed}
            onChange={(event) => setNote(event.target.value)}
            slotProps={{ htmlInput: { ...noSpell, maxLength: 120 } }}
          />
          <Checkbox
            label="Este banco é de teste: pode receber linhas do Spock e perdê-las"
            checked={confirmed}
            disabled={closed}
            onChange={(_, checked) => setConfirmed(checked)}
          />
          <div className={styles.actions}>
            <Button type="submit" variant="contained" size="small" disabled={closed || action.busy || !ready}>
              Marcar como banco de teste
            </Button>
          </div>
        </form>
      )}
    </PageSection>
  );
}

interface WriteCredentialsCardProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  data: TestDataView;
  closed: boolean;
  onChanged: () => void;
}

/**
 * A credencial de escrita de um banco de rede. É outra credencial, que não a de leitura do cadastro do banco nem a de teste da
 * aplicação: fica só na memória do motor, e depois de enviar o campo é limpo e só o estado aparece.
 */
export function WriteCredentialsCard({
  client,
  projectId,
  assessmentId,
  data,
  closed,
  onChanged
}: WriteCredentialsCardProps) {
  const action = useAction(onChanged);
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const { provided, expiresAt } = data.writeCredentials;
  const ready = username.trim() !== '' && password !== '';

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!ready) return;
    const sent = await action.run(
      () => setWriteCredentials(client, projectId, assessmentId, username.trim(), password),
      'Não foi possível guardar a credencial de escrita.',
      { success: () => 'Credencial de escrita guardada na memória do motor.' }
    );
    if (sent) {
      setUsername('');
      setPassword('');
    }
  };

  return (
    <PageSection
      title="Credencial de escrita"
      action={
        provided ? (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={action.busy}
            onClick={() =>
              void action.run(
                () => discardWriteCredentials(client, projectId, assessmentId),
                'Não foi possível descartar a credencial de escrita.',
                { success: () => 'Credencial de escrita descartada.' }
              )
            }
          >
            Descartar
          </Button>
        ) : null
      }
    >
      <p className={styles.muted}>
        Use um usuário só de teste, com permissão de escrita apenas no banco de teste. Não é a senha de leitura do
        cadastro do banco. Fica só na memória do motor, e some ao fechar o Spock ou quando a limpeza termina.
      </p>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      <p>
        {provided ? (
          <StatusChip tone="success">{`Informada${expiresAt ? ` até ${formatEngineDate(expiresAt)}` : ''}`}</StatusChip>
        ) : (
          <StatusChip tone="neutral">Não informada</StatusChip>
        )}
      </p>
      <form className={styles.fields} onSubmit={(event) => void submit(event)} aria-label="Credencial de escrita">
        <InputField
          label="Usuário de escrita"
          fullWidth
          value={username}
          disabled={closed || action.busy}
          autoComplete="off"
          onChange={(event) => setUsername(event.target.value)}
          slotProps={{ htmlInput: noSpell }}
        />
        <InputField
          label="Senha de escrita"
          type="password"
          fullWidth
          value={password}
          disabled={closed || action.busy}
          autoComplete="off"
          onChange={(event) => setPassword(event.target.value)}
          slotProps={{ htmlInput: noSpell }}
        />
        <div className={styles.actions}>
          <Button type="submit" variant="contained" size="small" disabled={closed || action.busy || !ready}>
            {provided ? 'Trocar credencial' : 'Guardar credencial'}
          </Button>
        </div>
      </form>
    </PageSection>
  );
}
