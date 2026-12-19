import type { McpStatus } from '@/features/agents';
import { AppIcon, StatusChip, SurfaceCard } from '@/shared/components';
import { pathTo, returnState } from '@/shared/routing';
import { cn, formatEngineDate } from '@/shared/utils';
import { Button, useFormContext, type Tone } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';
import { useNavigate } from 'react-router';

import styles from './ai-connections.module.scss';

interface Status {
  tone: Tone;
  label: string;
  detail: ReactNode;
}

const MCP_MISSING_DETAIL =
  'Se você já configurou à mão, ele aparece aqui na primeira vez que a ferramenta consultar o Spock.';

/** O que a pessoa lê sobre a ferramenta dela: só afirma "falta" quando o motor respondeu e nada foi registrado. */
export function mcpDisplay(mcp: McpStatus): Status {
  switch (mcp.state) {
    case 'checking':
      return { tone: 'neutral', label: 'Conferindo…', detail: null };
    case 'unknown':
      return {
        tone: 'neutral',
        label: 'Não foi possível conferir agora',
        detail: 'O motor não respondeu. O pedido começa normalmente.'
      };
    case 'missing':
      return { tone: 'neutral', label: 'Falta configurar · opcional', detail: MCP_MISSING_DETAIL };
    case 'configured':
      return {
        tone: 'success',
        label: `Configurado: ${mcp.tools.join(', ')}`,
        detail: mcp.lastUsedAt
          ? `Última consulta ao Spock em ${formatEngineDate(mcp.lastUsedAt)}.`
          : 'Reinicie a ferramenta e envie o pedido de teste para confirmar que ela enxerga o Spock.'
      };
  }
}

export function modelDisplay(configured: boolean | null): Status {
  if (configured === null) return { tone: 'neutral', label: 'Conferindo…', detail: null };
  if (configured) {
    return {
      tone: 'success',
      label: 'Configurado',
      detail: 'O pedido só o usa se você marcar a opção abaixo.'
    };
  }
  return {
    tone: 'neutral',
    label: 'Falta configurar · opcional',
    detail:
      'O pedido começa assim mesmo, sem planejamento automático nem análise com modelo, e nada é enviado ao provedor.'
  };
}

function Connection({
  kind,
  icon,
  title,
  flow,
  what,
  where,
  status,
  action,
  extra
}: {
  /** A ferramenta da pessoa e o modelo do motor têm identidade própria: só o motor é do Spock, e leva a cor da marca. */
  kind: 'tool' | 'engine';
  icon: ReactNode;
  title: string;
  /** Quem consulta quem: é o que separa uma conexão da outra. */
  flow: string;
  what: string;
  where: string;
  status: Status;
  action: ReactNode;
  /** O controle que depende desta conexão, dentro do próprio cartão. */
  extra?: ReactNode;
}) {
  const titleId = useId();
  return (
    <li className={styles.item}>
      <SurfaceCard
        as="section"
        className={cn(styles.card, kind === 'tool' ? styles.tool : styles.engine)}
        aria-labelledby={titleId}
      >
        <div className={styles.head}>
          <span className={styles.icon} aria-hidden="true">
            {icon}
          </span>
          <div className={styles.titles}>
            <h3 id={titleId} className={styles.title}>
              {title}
            </h3>
            <span className={styles.flow}>
              <span className={styles.arrow} aria-hidden="true">
                {kind === 'tool' ? '←' : '→'}
              </span>
              {flow}
            </span>
          </div>
        </div>
        <p className={styles.what}>{what}</p>
        <div className={styles.state}>
          <StatusChip tone={status.tone}>{status.label}</StatusChip>
          {status.detail ? <p className={styles.detail}>{status.detail}</p> : null}
        </div>
        {extra}
        <div className={styles.foot}>
          <span className={styles.where}>{where}</span>
          {action}
        </div>
      </SurfaceCard>
    </li>
  );
}

/**
 * As duas conexões de IA que um pedido pode usar, lado a lado e com o estado de cada uma. São independentes: ligar a
 * ferramenta de IA da pessoa (MCP) não configura o modelo do motor, e o contrário também.
 */
export function AiConnections({
  mcp,
  modelConfigured,
  modelControl
}: {
  mcp: McpStatus;
  modelConfigured: boolean | null;
  /** O controle de usar o modelo no pedido: fica dentro do cartão do modelo, que é onde ele faz sentido. */
  modelControl?: ReactNode;
}) {
  const navigate = useNavigate();
  const { getValues } = useFormContext();
  const mcpStatus = mcpDisplay(mcp);
  const modelStatus = modelDisplay(modelConfigured);

  // O que já foi escrito volta junto: configurar o MCP não pode custar o objetivo digitado.
  const backToRequest = () =>
    returnState({
      to: 'engineeringRequest',
      label: 'o pedido de engenharia',
      requestText: String(getValues('goal') ?? '')
    });
  const configureMcp = () => navigate(pathTo('agentsIde'), { state: backToRequest() });
  const configureModel = () => navigate(pathTo('connectionsModels'), { state: backToRequest() });

  return (
    <ul className={styles.list} aria-label="Conexões de IA">
      <Connection
        kind="tool"
        icon={<AppIcon name="service" size="inherit" />}
        title="Sua ferramenta de IA (MCP)"
        flow="A ferramenta consulta o Spock"
        what="Claude Code, Cursor ou Codex, que você já usa, passam a ler o contexto deste projeto pelo Spock. Não muda o planejamento do pedido."
        where="Em Agentes de IA › Usar na IDE"
        status={mcpStatus}
        action={
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            startIcon={<AppIcon name="settings" size="sm" />}
            onClick={configureMcp}
          >
            {mcp.state === 'configured' ? 'Ver configuração do MCP' : 'Configurar MCP'}
          </Button>
        }
      />
      <Connection
        kind="engine"
        icon={<AppIcon name="intelligence" size="inherit" />}
        title="Modelo de IA do motor"
        flow="O Spock consulta o provedor"
        what="OpenAI, Anthropic, Gemini ou outro provedor com chave neste computador. É ele que o motor chama para planejar e analisar o pedido."
        where="Em Conexões › Modelos de IA"
        status={modelStatus}
        extra={modelControl}
        action={
          <Button
            type="button"
            variant="outlined"
            color="inherit"
            size="small"
            startIcon={<AppIcon name="settings" size="sm" />}
            onClick={configureModel}
          >
            {modelConfigured ? 'Gerenciar modelos' : 'Configurar modelo'}
          </Button>
        }
      />
    </ul>
  );
}
