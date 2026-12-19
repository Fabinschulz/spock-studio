import {
  AgentPrompt,
  AppIcon,
  Disclosure,
  InlineNotice,
  LoadingState,
  PageSection,
  StatusChip
} from '@/shared/components';
import { useReloadable } from '@/shared/hooks';
import type { IacArchitectProposal, IacBlueprint } from '@/shared/schema';
import { cn } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState, type ReactNode } from 'react';

import type { IacApi } from '../../service/iac-api';
import styles from './generate.module.scss';

/** Pedido pronto para colar no agente que tem o MCP do Spock; o roteiro completo vem da ferramenta. */
export const sessionAgentPrompt = [
  'Use a ferramenta iac_architecture_prepare do Spock para propor a infraestrutura deste projeto.',
  'Pergunte o que o sistema precisa se eu não tiver dito, confira o desenho com iac_blueprint_check e grave a proposta onde a ferramenta indicar.',
  'Não escreva arquivos .tf e não rode plano nem apply: eu reviso e gero pelo Spock.'
].join('\n');

interface SessionProposalProps {
  api: IacApi;
  projectId: string;
  busy: boolean;
  onUse: (blueprint: IacBlueprint) => void;
}

const failing = (count: number) => `${count} ${count === 1 ? 'verificação falhando' : 'verificações falhando'}`;

/**
 * Modo Sessão: sem chave de IA no Spock, o agente que a pessoa já usa propõe o desenho e grava no projeto. O motor só
 * confere com as checagens da tela; usar o desenho preenche o formulário, e gerar continua sendo a revisão do diff.
 */
export function SessionProposal({ api, projectId, busy, onUse }: SessionProposalProps) {
  const load = useCallback(() => api.architectProposal(projectId), [api, projectId]);
  const proposal = useReloadable(load);
  const [used, setUsed] = useState(false);

  const reread = (
    <Button
      type="button"
      variant="outlined"
      size="small"
      startIcon={<AppIcon name="refresh" size="sm" />}
      disabled={busy}
      onClick={() => {
        setUsed(false);
        proposal.reload();
      }}
    >
      Ler a proposta de novo
    </Button>
  );

  return (
    <PageSection
      variant="panel"
      title="Com o seu agente"
      description="Sem chave de IA no Spock: o agente com MCP monta o desenho, confere e grava a proposta no projeto."
      action={<StatusChip tone="info">Ferramenta externa</StatusChip>}
    >
      <Disclosure summary="Como funciona com o seu agente">
        <ol className={styles.handoff} aria-label="Como funciona com o seu agente">
          <li>Copie o pedido e cole no agente</li>
          <li>O agente grava a proposta</li>
          <li>Leia a proposta aqui</li>
        </ol>
      </Disclosure>
      <AgentPrompt prompt={sessionAgentPrompt} label="Pedido para o agente" />

      {!proposal.settled ? (
        <LoadingState>Procurando a proposta gravada pelo agente…</LoadingState>
      ) : proposal.error ? (
        <InlineNotice tone="danger" title="Não foi possível ler a proposta do agente">
          <p className={styles.hint}>O arquivo pode estar sendo gravado agora. Tente ler de novo em alguns segundos.</p>
          <div className={styles.actions}>{reread}</div>
        </InlineNotice>
      ) : proposal.value ? (
        <ProposalResult
          proposal={proposal.value}
          busy={busy}
          used={used}
          reread={reread}
          onUse={(blueprint) => {
            onUse(blueprint);
            setUsed(true);
          }}
        />
      ) : (
        <div className={styles.waiting}>
          <AppIcon name="pending" size="inherit" />
          <p>
            <strong>Aguardando o agente.</strong> Nenhuma proposta gravada ainda; depois que o agente terminar, leia de
            novo.
          </p>
          {reread}
        </div>
      )}
    </PageSection>
  );
}

interface ProposalResultProps {
  proposal: IacArchitectProposal;
  busy: boolean;
  used: boolean;
  reread: ReactNode;
  onUse: (blueprint: IacBlueprint) => void;
}

function ProposalResult({ proposal, busy, used, reread, onUse }: ProposalResultProps) {
  const failed = proposal.checks.filter((check) => !check.passed);
  const { blueprint } = proposal;

  if (blueprint === null) {
    return (
      <InlineNotice tone="warning" title="A proposta não está no formato esperado">
        <p className={styles.hint}>
          O arquivo <code className={styles.path}>{proposal.path}</code> não tem o desenho que o Spock lê. Peça ao
          agente para gravar de novo e leia outra vez.
        </p>
        <div className={styles.actions}>{reread}</div>
      </InlineNotice>
    );
  }

  return (
    <div
      className={cn(styles.result, failed.length === 0 ? styles.resultSuccess : styles.resultWarning)}
      role="group"
      aria-label="Proposta do agente"
    >
      <div className={styles.resultHead}>
        {failed.length === 0 ? (
          <StatusChip tone="success">Passa em todas as verificações</StatusChip>
        ) : (
          <StatusChip tone="warning">{failing(failed.length)}</StatusChip>
        )}
        <code className={styles.path}>{proposal.path}</code>
      </div>
      {proposal.notes?.services.length ? (
        <Disclosure summary="Serviços propostos">
          <ul className={styles.list}>
            {proposal.notes.services.map((service) => (
              <li key={service.name}>
                <strong>{service.name}</strong>: {service.reason}
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {proposal.notes?.risks.length ? (
        <Disclosure summary="Riscos apontados">
          <ul className={styles.list}>
            {proposal.notes.risks.map((risk) => (
              <li key={risk}>{risk}</li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {failed.length > 0 ? (
        <div className={styles.labeled}>
          <span className={styles.label}>Complete no formulário depois de usar</span>
          <ul className={styles.list} aria-label="Verificações da proposta">
            {failed.map((check) => (
              <li key={check.id}>
                {check.description}
                {check.detail ? ` (${check.detail})` : ''}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      <div className={styles.actions}>
        <Button type="button" variant="contained" disabled={busy} onClick={() => onUse(blueprint)}>
          Usar este desenho
        </Button>
        {reread}
      </div>
      {used ? (
        <p className={styles.hint} role="status">
          Desenho aplicado ao formulário. Confira conta, rede e componentes nos passos abaixo.
        </p>
      ) : null}
    </div>
  );
}
