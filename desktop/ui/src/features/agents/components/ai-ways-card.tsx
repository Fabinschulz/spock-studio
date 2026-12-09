import { StatusLabel, SurfaceCard } from '@/shared/components';
import type { AiTool } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';

import { usableAgents } from '../domain/ai-ways';
import styles from './ai-ways-card.module.scss';

interface AiWaysCardProps {
  /** A chave de algum provedor está guardada? `null` enquanto o motor não respondeu. */
  modelConfigured: boolean | null;
  /** As ferramentas de IA conhecidas; `null` enquanto o motor não respondeu. */
  tools: readonly AiTool[] | null;
  /** Para onde vai "Configurar a chave"; sem isso o botão some (a tela já é a da chave). */
  keyTo?: string;
  /** Para onde vai "Ligar o agente ao projeto". */
  agentTo: string;
  /** Ações secundárias de quem hospeda o cartão (ocultar, ver os outros passos), à esquerda das principais. */
  footer?: ReactNode;
}

/**
 * As duas maneiras de o Spock usar IA, lado a lado e com o estado de cada uma: a chave de um provedor, ou um agente que
 * já está instalado (Claude Code, Cursor, Codex), ligado ao projeto pelo MCP e sem chave. Fica acima da dobra porque é o
 * que destrava o resto do fluxo.
 */
export function AiWaysCard({ modelConfigured, tools, keyTo, agentTo, footer }: AiWaysCardProps) {
  const titleId = useId();
  const agents = usableAgents(tools);
  const others = tools?.filter((tool) => tool.installed && !tool.harnessSupport) ?? [];

  return (
    <SurfaceCard as="section" tone="quiet" className={styles.card} aria-labelledby={titleId}>
      <h2 id={titleId} className={styles.heading}>
        Duas maneiras de usar IA no Spock
      </h2>
      <div className={styles.ways}>
        <div className={styles.way}>
          <p className={styles.wayTitle}>Chave de um provedor</p>
          <StatusLabel tone={modelConfigured ? 'success' : 'neutral'}>
            {modelConfigured === null ? 'Conferindo…' : modelConfigured ? 'Chave configurada' : 'Sem chave'}
          </StatusLabel>
          <p className={styles.wayText}>
            Você cola a chave de um provedor (OpenAI, Anthropic, Gemini…) e o Spock chama o modelo direto. A chave fica
            só neste computador.
          </p>
          {keyTo ? (
            <Button variant={modelConfigured ? 'outlined' : 'contained'} href={keyTo} className={styles.action}>
              {modelConfigured ? 'Gerenciar chaves' : 'Configurar a chave'}
            </Button>
          ) : null}
        </div>

        <div className={styles.way}>
          <p className={styles.wayTitle}>Agente instalado neste computador</p>
          <StatusLabel tone={agents === null ? 'neutral' : agents.length > 0 ? 'success' : 'neutral'}>
            {agents === null
              ? 'Conferindo…'
              : agents.length > 0
                ? agents.map((tool) => tool.name).join(', ')
                : 'Nenhum agente encontrado'}
          </StatusLabel>
          <p className={styles.wayText}>
            Com Claude Code, Cursor ou Codex, o Spock cria o MCP dele no projeto e o agente trabalha com o contexto do
            Spock, sem chave.
            {agents !== null && agents.length === 0 && others.length > 0
              ? ` Encontrei ${others.map((tool) => tool.name).join(', ')}, que o Spock ainda não liga ao projeto.`
              : ''}
          </p>
          <Button variant={modelConfigured ? 'outlined' : 'contained'} href={agentTo} className={styles.action}>
            {agents !== null && agents.length > 0 ? 'Ligar o agente ao projeto' : 'Ver como instalar e ligar'}
          </Button>
        </div>
      </div>
      {footer ? <div className={styles.footer}>{footer}</div> : null}
    </SurfaceCard>
  );
}
