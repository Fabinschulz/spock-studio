import { StatusChip, SurfaceCard } from '@/shared/components/ui';
import { useCopyToClipboard } from '@/shared/hooks';
import type { AiTool } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useId } from 'react';

import styles from './agent-handoff-card.module.scss';

interface AgentHandoffCardProps {
  /** O texto que a pessoa leva ao agente. */
  prompt: string;
  /** A branch em que o agente deve trabalhar. */
  branch: string;
  /** Os agentes que o Spock liga ao projeto e que estão instalados; `null` enquanto o motor não respondeu. */
  agents: readonly AiTool[] | null;
  /** A pessoa copiou o pedido: a entrega aconteceu. */
  onHandedOff: () => void;
  onConnectAgent: () => void;
  onCheckDelivery: () => void;
}

/**
 * A entrega da tarefa ao agente em três gestos: copiar o pedido, abrir o agente na pasta do projeto e voltar para
 * conferir. O agente cria a branch e o PR; o Spock não escreve código nesta execução, e o cartão diz isso em vez de
 * deixar a pessoa supor.
 */
export function AgentHandoffCard({
  prompt,
  branch,
  agents,
  onHandedOff,
  onConnectAgent,
  onCheckDelivery
}: AgentHandoffCardProps) {
  const titleId = useId();
  const clipboard = useCopyToClipboard({ resetAfterMs: 4000 });
  const branchCopy = useCopyToClipboard({ resetAfterMs: 2000 });

  useEffect(() => {
    if (clipboard.state === 'copied') onHandedOff();
  }, [clipboard.state, onHandedOff]);

  return (
    <SurfaceCard
      as="section"
      id="implementacao"
      tabIndex={-1}
      className={styles.root}
      aria-labelledby={titleId}
      data-testid="agent-handoff"
    >
      <h2 id={titleId} className={styles.title}>
        Implementar com o agente
      </h2>

      <ol className={styles.steps}>
        <li className={styles.step}>
          <p className={styles.stepTitle}>Copie o pedido</p>
          <div className={styles.row}>
            <Button type="button" size="small" variant="contained" onClick={() => void clipboard.copy(prompt)}>
              {clipboard.state === 'copied' ? 'Copiado' : 'Copiar pedido ao agente'}
            </Button>
            <StatusChip tone="neutral">{`Branch: ${branch}`}</StatusChip>
            <Button type="button" size="small" variant="text" onClick={() => void branchCopy.copy(branch)}>
              {branchCopy.state === 'copied' ? 'Copiada' : 'Copiar branch'}
            </Button>
          </div>
          {clipboard.state === 'failed' ? (
            <p role="alert" className={styles.warning}>
              Não consegui copiar. Selecione o texto abaixo e copie à mão.
            </p>
          ) : null}
          <details className={styles.preview} open={clipboard.state === 'failed'}>
            <summary>Ver o texto</summary>
            <pre className={styles.prompt}>{prompt}</pre>
          </details>
        </li>

        <li className={styles.step}>
          <p className={styles.stepTitle}>Abra o agente na pasta do projeto e cole</p>
          {agents === null ? (
            <p className={styles.hint}>Conferindo os agentes instalados…</p>
          ) : agents.length > 0 ? (
            <p className={styles.hint}>
              Pronto para usar: {agents.map((agent) => agent.name).join(', ')}. Ele cria a branch, implementa e abre o
              PR.
            </p>
          ) : (
            <div className={styles.row}>
              <p className={styles.hint}>Nenhum agente está ligado ao projeto.</p>
              <Button type="button" size="small" variant="outlined" onClick={onConnectAgent}>
                Ligar o agente ao projeto
              </Button>
            </div>
          )}
        </li>

        <li className={styles.step}>
          <p className={styles.stepTitle}>Volte aqui quando ele terminar</p>
          <div className={styles.row}>
            <Button type="button" size="small" variant="outlined" onClick={onCheckDelivery}>
              Conferir a entrega
            </Button>
            <p className={styles.hint}>O Spock revisa as alterações. O merge continua sendo seu.</p>
          </div>
        </li>
      </ol>
    </SurfaceCard>
  );
}
