import type { EngineClient } from '@/shared/api';
import { AppIcon, ConfirmGate, EmptyPanel, InlineNotice, SelectInput } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { ModernizationPair, ModernizationPairList } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import shared from '../modernization/modernization.module.scss';
import { pairLabel, pairRequest, type PairRole } from '../../domain/parity';
import { createPair, removePair } from '../../service/project-api';

interface PairPanelProps {
  client: EngineClient;
  projectId: string;
  /** Os pares em que o projeto aberto é um dos lados. */
  pairs: ModernizationPair[];
  projects: ModernizationPairList['projects'];
  selected: ModernizationPair | null;
  onSelect: (pairId: string) => void;
  onChange: () => void;
}

/**
 * O par de modernização do projeto aberto: qual é, quem é o legado e quem é o moderno. Criar e remover são pedidos só da
 * pessoa; remover apaga também as declarações do par, por isso pede confirmação.
 */
export function PairPanel({ client, projectId, pairs, projects, selected, onSelect, onChange }: PairPanelProps) {
  const action = useAction(onChange);
  const [creating, setCreating] = useState(false);
  const others = projects.filter((project) => project.projectId !== projectId);

  const create = async (role: PairRole, otherProjectId: string) => {
    const { legacyProjectId, modernProjectId } = pairRequest(projectId, role, otherProjectId);
    const created = await action.run(
      async () => {
        const pair = await createPair(client, legacyProjectId, modernProjectId);
        onSelect(pair.id);
        return pair;
      },
      'Não foi possível criar o par de modernização.',
      { success: (pair) => `Par criado: ${pairLabel(pair)}. Calcule a paridade para ver as funcionalidades.` }
    );
    if (created) setCreating(false);
  };

  const remove = (pair: ModernizationPair) =>
    action.run(() => removePair(client, pair.id), 'Não foi possível remover o par de modernização.', {
      success: (removal) =>
        removal.spaceDropped
          ? 'Par removido, com o espaço de comparação e as declarações dele.'
          : `Par removido com as declarações dele. O espaço de comparação não pôde ser apagado: ${
              removal.limitations.map((limit) => limit.message).join(' ') || 'o motivo não foi informado.'
            }`
    });

  const form = (
    <PairForm
      others={others}
      busy={action.busy}
      onSubmit={create}
      onCancel={selected ? () => setCreating(false) : null}
    />
  );

  return (
    <section className={shared.group} aria-label="Par de modernização">
      <div className={shared.groupHead}>
        <h3 className={shared.groupTitle}>Par de modernização</h3>
        <span className={shared.groupHint}>O projeto legado e o projeto moderno que o substitui</span>
      </div>

      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}

      {selected ? (
        <>
          {pairs.length > 1 ? (
            <SelectInput
              label="Par"
              fullWidth
              disabled={action.busy}
              value={selected.id}
              onChange={(event) => onSelect(String(event.target.value))}
              options={pairs.map((pair) => ({ label: pairLabel(pair), value: pair.id }))}
            />
          ) : null}
          <dl className={shared.facts}>
            <div>
              <dt>Legado</dt>
              <dd>{selected.legacy.displayName}</dd>
            </div>
            <div>
              <dt>Moderno</dt>
              <dd>{selected.modern.displayName}</dd>
            </div>
          </dl>
          <p className={shared.path}>
            {selected.id} · criado <time dateTime={selected.createdAt}>{formatEngineDate(selected.createdAt)}</time>
          </p>
          {creating ? (
            form
          ) : (
            <div className={shared.decideActions}>
              <ConfirmGate
                label="Remover o par de modernização"
                confirmLabel="Remover o par"
                cancelLabel="Manter"
                busy={action.busy}
                message={`Remover o par ${pairLabel(selected)} apaga o espaço de comparação e todas as declarações de paridade dele. As declarações não voltam.`}
                onConfirm={() => void remove(selected)}
              >
                {(ask) => (
                  <>
                    <Button
                      type="button"
                      variant="outlined"
                      color="inherit"
                      size="small"
                      disabled={action.busy}
                      onClick={() => setCreating(true)}
                    >
                      Criar outro par
                    </Button>
                    <Button
                      type="button"
                      variant="outlined"
                      color="inherit"
                      size="small"
                      disabled={action.busy}
                      onClick={ask}
                    >
                      Remover o par
                    </Button>
                  </>
                )}
              </ConfirmGate>
            </div>
          )}
        </>
      ) : (
        <EmptyPanel
          compact
          icon={<AppIcon name="architecture" size="inherit" />}
          title="Este projeto não está em nenhum par de modernização"
        >
          A paridade compara um projeto legado com o projeto moderno que o substitui. Sem par não há o que comparar, e
          isso não diz nada sobre a migração.
        </EmptyPanel>
      )}

      {selected ? null : form}
    </section>
  );
}

function PairForm({
  others,
  busy,
  onSubmit,
  onCancel
}: {
  others: ModernizationPairList['projects'];
  busy: boolean;
  onSubmit: (role: PairRole, otherProjectId: string) => void;
  /** Nulo quando não há par nenhum: o formulário é o único caminho e não tem do que desistir. */
  onCancel: (() => void) | null;
}) {
  const [role, setRole] = useState<PairRole>('legacy');
  const [other, setOther] = useState('');

  if (others.length === 0) {
    return (
      <p className={shared.lead}>
        Para criar um par, abra no Spock a pasta do outro projeto: os dois lados precisam estar entre os projetos
        autorizados.
      </p>
    );
  }

  return (
    <form
      className={shared.stack}
      aria-label="Criar par de modernização"
      onSubmit={(event) => {
        event.preventDefault();
        if (other) onSubmit(role, other);
      }}
    >
      <div className={shared.destinationRow}>
        <SelectInput
          label="Este projeto é o"
          fullWidth
          disabled={busy}
          value={role}
          onChange={(event) => setRole(event.target.value === 'modern' ? 'modern' : 'legacy')}
          options={[
            { label: 'Legado (o que será substituído)', value: 'legacy' },
            { label: 'Moderno (o que substitui)', value: 'modern' }
          ]}
        />
        <SelectInput
          label={role === 'legacy' ? 'Projeto moderno' : 'Projeto legado'}
          fullWidth
          disabled={busy}
          value={other}
          onChange={(event) => setOther(String(event.target.value))}
          options={others.map((project) => ({ label: project.displayName, value: project.projectId }))}
        />
      </div>
      <p className={shared.lead}>
        Criar o par não compara nada ainda e não grava em nenhum dos dois projetos. Os mesmos dois projetos formam um
        par só.
      </p>
      <div className={shared.decideActions}>
        <Button type="submit" variant="contained" disabled={busy || other === ''}>
          {busy ? 'Criando…' : 'Criar par'}
        </Button>
        {onCancel ? (
          <Button type="button" variant="outlined" color="inherit" disabled={busy} onClick={onCancel}>
            Cancelar
          </Button>
        ) : null}
      </div>
    </form>
  );
}
