import { formatEngineDate } from '@/shared/utils';
import { ConfirmAction, Disclosure, SelectInput, StatusChip } from '@/shared/components';
import type { Connector, IdeLevel, ProjectIntegration, SyncExecution } from '@/shared/schema';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useId, useState } from 'react';

import { CONNECTION_STATUS, SYNC_STATUS, itemsSummary, syncCounts } from '../../domain/labels';
import styles from '../../integrations-page.module.scss';
import type { ScopeChange } from '../../service/integration-api';
import { SyncHistory } from './sync-history';

interface IntegrationRowProps {
  integration: ProjectIntegration;
  connector: Connector | undefined;
  busy: boolean;
  onSync: () => void;
  onConfigure: (change: Pick<ScopeChange, 'dataKinds' | 'feedsKnowledge' | 'ide' | 'trackProgress'>) => void;
  onUnlink: () => void;
  loadHistory: () => Promise<SyncExecution[]>;
}

type Panel = 'none' | 'scope' | 'history' | 'confirming-unlink';

const IDE_LEVELS: { label: string; value: IdeLevel }[] = [
  { label: 'Nada', value: 'none' },
  { label: 'Números e datas', value: 'summary' },
  { label: 'Números e dados de cada item', value: 'items' },
  { label: 'Números, dados e descrição de cada item', value: 'full' }
];

const IDE_LEVEL_HINT: Record<IdeLevel, string> = {
  none: 'Nada desta fonte chega às IDEs que usam o Spock, nem que ela existe.',
  summary: 'As IDEs recebem contagens, situações e datas calculadas pelo motor, nunca títulos nem descrições de itens.',
  items:
    'Mais título, situação, prioridade, prazo, marcos e bloqueios do item que a IDE pedir pelo id, sem a descrição.',
  full: 'Mais a descrição do item que a IDE pedir pelo id. Nela costumam estar os critérios de aceite.'
};
type DataKind = Connector['dataKinds'][number];

function removalText(count: number, label: string): string {
  if (count === 0) return `Ainda não há itens de ${label} sincronizados; o projeto só deixa de ler esse tipo.`;
  const removed =
    count === 1 ? '1 item já sincronizado será apagado' : `${count} itens já sincronizados serão apagados`;
  return `${removed} deste computador (${label}). Nada muda no provedor.`;
}

export function IntegrationRow({
  integration,
  connector,
  busy,
  onSync,
  onConfigure,
  onUnlink,
  loadHistory
}: IntegrationRowProps) {
  const [panel, setPanel] = useState<Panel>('none');
  const [removing, setRemoving] = useState<DataKind | null>(null);
  const panelId = useId();
  const { scope, policy, lastSync, syncing, items } = integration;
  const usable = integration.connectionStatus === 'connected';
  // Só o conector que sabe escrever no provedor oferece a chave; os que só leem nunca a mostram.
  const canWrite = (connector?.scopedToken?.publishScopes.length ?? 0) > 0;
  const toggle = (target: Panel) => setPanel((current) => (current === target ? 'none' : target));

  return (
    <li className={styles.row}>
      <div className={styles.rowHead}>
        <div>
          <span className={styles.rowTitle}>{scope.resourceName}</span>
          <span className={styles.meta}>
            {' '}
            · {connector?.name ?? integration.provider} · conexão {integration.connectionName}
          </span>
        </div>
        {syncing ? (
          <StatusChip tone="info">Sincronizando</StatusChip>
        ) : lastSync ? (
          <StatusChip tone={SYNC_STATUS[lastSync.status].tone}>{SYNC_STATUS[lastSync.status].label}</StatusChip>
        ) : null}
      </div>

      <p className={styles.meta}>
        {[
          itemsSummary(integration, connector),
          items.lastSyncedAt ? `lido ${formatEngineDate(items.lastSyncedAt)}` : null,
          lastSync && !syncing ? `última sincronização: ${syncCounts(lastSync)}` : null
        ]
          .filter((part) => part !== null)
          .join(' · ')}
      </p>
      {lastSync?.error && !syncing ? <p className={styles.error}>{lastSync.error.message}</p> : null}
      {!usable ? (
        <p className={styles.meta}>
          A conexão está {CONNECTION_STATUS[integration.connectionStatus].label.toLowerCase()}: os dados acima são da
          última leitura. Para voltar a sincronizar, resolva a conexão {integration.connectionName} em Conexões.
        </p>
      ) : null}

      <div className={styles.actions}>
        <span className={styles.destructive}>
          <Button type="button" variant="text" disabled={busy || syncing} onClick={() => toggle('confirming-unlink')}>
            Desvincular
          </Button>
        </span>
        <Button
          type="button"
          variant="outlined"
          aria-expanded={panel === 'scope'}
          aria-controls={panelId}
          onClick={() => toggle('scope')}
        >
          Ajustar recorte
        </Button>
        <Button
          type="button"
          variant="outlined"
          aria-expanded={panel === 'history'}
          aria-controls={panelId}
          onClick={() => toggle('history')}
        >
          Histórico
        </Button>
        <Button type="button" variant="contained" disabled={busy || syncing || !usable} onClick={onSync}>
          {syncing ? 'Sincronizando…' : 'Sincronizar'}
        </Button>
      </div>

      <div id={panelId}>
        {panel === 'scope' ? (
          <fieldset className={styles.kinds} disabled={busy || syncing}>
            <legend>Dados que este projeto pode ler de {scope.resourceName}</legend>
            <Disclosure
              summary={`Dados lidos (${scope.dataKinds.length} de ${connector?.dataKinds.length ?? scope.dataKinds.length} tipos)`}
              defaultOpen
            >
              <div className={styles.group}>
                {(connector?.dataKinds ?? []).map((kind) => {
                  const enabled = scope.dataKinds.includes(kind.id);
                  return (
                    <Checkbox
                      key={kind.id}
                      label={kind.label}
                      checked={enabled}
                      disabled={enabled && scope.dataKinds.length === 1}
                      onChange={(_, checked) =>
                        checked ? onConfigure({ dataKinds: [...scope.dataKinds, kind.id] }) : setRemoving(kind)
                      }
                    />
                  );
                })}
                {removing ? (
                  <ConfirmAction
                    label={`Parar de ler ${removing.label}`}
                    confirmLabel="Parar de ler e apagar"
                    busy={busy}
                    onConfirm={() => {
                      onConfigure({ dataKinds: scope.dataKinds.filter((id) => id !== removing.id) });
                      setRemoving(null);
                    }}
                    onCancel={() => setRemoving(null)}
                  >
                    {removalText(items.byKind[removing.id] ?? 0, removing.label)}
                  </ConfirmAction>
                ) : null}
                <p className={styles.hint}>Pelo menos um tipo fica marcado: para não ler mais nada, desvincule.</p>
              </div>
            </Disclosure>
            <Disclosure summary="Compartilhamento com agentes e IDEs" defaultOpen>
              <div className={styles.group}>
                <Checkbox
                  label="Permitir que estes dados sirvam de contexto para os agentes"
                  checked={policy.feedsKnowledge}
                  onChange={(_, checked) => onConfigure({ feedsKnowledge: checked })}
                />
                <p className={styles.hint}>
                  Ligado, os itens entram no índice do projeto e podem chegar ao provedor de IA quando um agente ou o
                  assistente os usa, marcados como fonte externa e sem segredos. Desligado, ficam só nas visões de
                  acompanhamento. O detalhe do que vai está em Conhecimento.
                </p>
                <SelectInput
                  label="O que as IDEs conectadas recebem desta fonte"
                  fullWidth
                  value={policy.ide}
                  onChange={(event) => onConfigure({ ide: String(event.target.value) as IdeLevel })}
                  options={IDE_LEVELS}
                />
                <p className={styles.hint}>
                  {IDE_LEVEL_HINT[policy.ide]} A tela do Spock continua vendo tudo, e a descrição de um item, quando
                  liberada, vai marcada como texto de terceiros.
                </p>
              </div>
            </Disclosure>
            {canWrite ? (
              <Disclosure summary="Acompanhamento no provedor" defaultOpen>
                <div className={styles.group}>
                  <Checkbox
                    label="Atualizar o card quando o Spock iniciar a análise de uma tarefa"
                    checked={policy.trackProgress === true}
                    onChange={(_, checked) => onConfigure({ trackProgress: checked })}
                  />
                  <p className={styles.hint}>
                    Ligado, ao abrir uma tarefa deste projeto o Spock comenta no card que a análise começou e o move
                    para o status de andamento, se ainda estiver em &quot;a fazer&quot;. Nunca desfaz progresso, não
                    repete a escrita para uma tarefa que já existia e registra cada atualização na linha do tempo.
                    Desligado por padrão: é uma escrita no provedor, feita com a credencial desta conexão.
                  </p>
                </div>
              </Disclosure>
            ) : null}
          </fieldset>
        ) : null}

        {panel === 'history' ? <SyncHistory key={`${lastSync?.id}:${lastSync?.status}`} load={loadHistory} /> : null}

        {panel === 'confirming-unlink' ? (
          <ConfirmAction
            label={`Desvincular ${scope.resourceName}`}
            confirmLabel="Desvincular e apagar"
            busy={busy}
            onConfirm={onUnlink}
            onCancel={() => setPanel('none')}
          >
            O vínculo e {items.total === 1 ? 'o item sincronizado' : `os ${items.total} itens sincronizados`} por ele
            serão apagados deste computador. Nada muda no provedor.
          </ConfirmAction>
        ) : null}
      </div>
    </li>
  );
}
