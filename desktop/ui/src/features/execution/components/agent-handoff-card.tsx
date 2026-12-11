import { canOpenInTerminal } from '@/features/terminal';
import { StatusChip, SurfaceCard } from '@/shared/components/ui';
import { useCopyToClipboard } from '@/shared/hooks';
import type { AiTool, ProjectHarness } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useId, useState } from 'react';

import type { TaskEnvironmentState } from '../hooks/use-task-environment';
import styles from './agent-handoff-card.module.scss';

interface AgentHandoffCardProps {
  /** O texto que a pessoa leva ao agente. */
  prompt: string;
  /** A branch em que o agente deve trabalhar. */
  branch: string;
  /** Os agentes que o Spock liga ao projeto e que estão instalados; `null` enquanto o motor não respondeu. */
  agents: readonly AiTool[] | null;
  /** O ambiente isolado da tarefa (a worktree que o Spock prepara a pedido da pessoa). */
  environment: TaskEnvironmentState;
  onPrepareEnvironment: () => void;
  /** Abre o agente no terminal integrado, na pasta do ambiente. Ausente fora do aplicativo desktop. */
  onOpenAgent?: (agentId: string) => void;
  /** A pessoa copiou o pedido: a entrega aconteceu. */
  onHandedOff: () => void;
  onConnectAgent: () => void;
  onCheckDelivery: () => void;
  /** O harness que o projeto já tem; nulo enquanto o motor não respondeu ou se a leitura falhou. */
  harness?: ProjectHarness | null;
  /** Leva à tela de Configurar, onde a pessoa vê a proposta e aprova antes de qualquer arquivo ser gravado. */
  onConfigureHarness?: () => void;
}

/**
 * A entrega da tarefa ao agente em gestos pequenos: preparar o ambiente isolado (opcional), copiar o pedido, abrir o agente
 * na pasta certa e voltar para conferir. O agente implementa e abre o PR; o Spock não escreve código nesta execução. O único
 * que ele grava é a worktree, e só depois de a pessoa confirmar o que será criado.
 */
export function AgentHandoffCard({
  prompt,
  branch,
  agents,
  environment,
  onPrepareEnvironment,
  onOpenAgent,
  onHandedOff,
  onConnectAgent,
  onCheckDelivery,
  harness = null,
  onConfigureHarness
}: AgentHandoffCardProps) {
  const titleId = useId();
  const clipboard = useCopyToClipboard({ resetAfterMs: 4000 });
  const branchCopy = useCopyToClipboard({ resetAfterMs: 2000 });
  const pathCopy = useCopyToClipboard({ resetAfterMs: 2000 });
  const [confirming, setConfirming] = useState(false);
  const [opening, setOpening] = useState<AiTool | null>(null);
  const worktree = environment.status === 'ready' ? environment.environment.worktreePath : null;
  const openable = worktree && onOpenAgent && agents ? agents.filter((agent) => canOpenInTerminal(agent.id)) : [];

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

      {harness ? (
        <div className={styles.step} data-testid="project-harness">
          {harness.state === 'configured' ? (
            <div className={styles.row}>
              <StatusChip tone="info">Harness do projeto achado</StatusChip>
              <p className={styles.hint}>
                O pedido manda o agente ler as instruções do projeto, seguir o ciclo dele e rodar os gates. O Spock só
                mede o lint do harness e a validação da especificação, e só se você autorizar na Qualidade: lá também
                aparece o que foi lido da entrega.
              </p>
            </div>
          ) : (
            <>
              <div className={styles.row}>
                <StatusChip tone="warning">
                  {harness.state === 'absent' ? 'Projeto sem harness' : 'Harness do projeto incompleto'}
                </StatusChip>
              </div>
              <p className={styles.hint}>
                {harness.state === 'absent'
                  ? 'Sem instruções, skills e gates no projeto, o agente trabalha só com o que a análise diz, e a qualidade da entrega depende mais da sorte.'
                  : 'O projeto tem só parte do harness (instruções, skills, agentes, regras e gates). O que falta o agente não segue.'}{' '}
                O Spock monta uma proposta; você revisa e aprova antes de qualquer arquivo ser gravado.
              </p>
              {onConfigureHarness ? (
                <div className={styles.row}>
                  <Button type="button" size="small" variant="outlined" onClick={onConfigureHarness}>
                    Configurar o harness do projeto
                  </Button>
                </div>
              ) : null}
            </>
          )}
        </div>
      ) : null}

      <ol className={styles.steps}>
        <li className={styles.step} data-testid="task-environment">
          <p className={styles.stepTitle}>Prepare um ambiente isolado (opcional)</p>
          {worktree ? (
            <>
              <div className={styles.row}>
                <StatusChip tone="success">Ambiente pronto</StatusChip>
                <Button type="button" size="small" variant="text" onClick={() => void pathCopy.copy(worktree)}>
                  {pathCopy.state === 'copied' ? 'Caminho copiado' : 'Copiar caminho da pasta'}
                </Button>
              </div>
              <p className={styles.hint}>{worktree}</p>
              <p className={styles.hint}>Abra o agente nessa pasta, não na pasta principal do projeto.</p>
            </>
          ) : environment.status === 'preparing' ? (
            <p className={styles.hint} role="status">
              Preparando o ambiente…
            </p>
          ) : confirming ? (
            <>
              <p className={styles.hint}>
                O Spock vai criar a branch {branch}, a partir da branch principal, e uma pasta de trabalho separada na
                pasta de dados dele. Sua pasta, a branch aberta e as alterações em andamento não mudam, e os hooks do
                projeto não rodam.
              </p>
              <div className={styles.row}>
                <Button
                  type="button"
                  size="small"
                  variant="contained"
                  onClick={() => {
                    setConfirming(false);
                    onPrepareEnvironment();
                  }}
                >
                  Criar ambiente
                </Button>
                <Button type="button" size="small" variant="text" onClick={() => setConfirming(false)}>
                  Cancelar
                </Button>
              </div>
            </>
          ) : (
            <div className={styles.row}>
              <Button type="button" size="small" variant="outlined" onClick={() => setConfirming(true)}>
                Preparar ambiente
              </Button>
              <p className={styles.hint}>Sem isso, o agente cria a branch na pasta do projeto.</p>
            </div>
          )}
          {environment.status === 'failed' ? (
            <p role="alert" className={styles.warning}>
              {environment.message}
            </p>
          ) : null}
        </li>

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
          <p className={styles.stepTitle}>
            {worktree ? 'Abra o agente na pasta do ambiente e cole' : 'Abra o agente na pasta do projeto e cole'}
          </p>
          {agents === null ? (
            <p className={styles.hint}>Conferindo os agentes instalados…</p>
          ) : agents.length > 0 ? (
            <p className={styles.hint}>
              Pronto para usar: {agents.map((agent) => agent.name).join(', ')}.{' '}
              {worktree ? 'Ele implementa e abre o PR.' : 'Ele cria a branch, implementa e abre o PR.'}
            </p>
          ) : (
            <div className={styles.row}>
              <p className={styles.hint}>Nenhum agente está ligado ao projeto.</p>
              <Button type="button" size="small" variant="outlined" onClick={onConnectAgent}>
                Ligar o agente ao projeto
              </Button>
            </div>
          )}
          {openable.length > 0 && onOpenAgent ? (
            opening ? (
              <>
                <p className={styles.hint}>
                  O Spock abre o terminal integrado na pasta do ambiente, no lugar do terminal atual, e digita o comando
                  do {opening.name} com o pedido guardado. O que o agente pode fazer segue as permissões dele.
                </p>
                <div className={styles.row}>
                  <Button
                    type="button"
                    size="small"
                    variant="contained"
                    onClick={() => {
                      onOpenAgent(opening.id);
                      setOpening(null);
                    }}
                  >
                    Abrir agora
                  </Button>
                  <Button type="button" size="small" variant="text" onClick={() => setOpening(null)}>
                    Cancelar
                  </Button>
                </div>
              </>
            ) : (
              <div className={styles.row}>
                {openable.map((agent) => (
                  <Button
                    key={agent.id}
                    type="button"
                    size="small"
                    variant="outlined"
                    onClick={() => setOpening(agent)}
                  >
                    {`Abrir ${agent.name} no ambiente`}
                  </Button>
                ))}
              </div>
            )
          ) : null}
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
