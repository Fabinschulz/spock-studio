import { arriveIn, changeIn, useArrivals, useChangeMotion } from '@/shared/motion';
import type { ConversationToolUse, ConversationTurn } from '@/shared/schema';
import { useRef } from 'react';

import type { ConversationStage } from '../hooks/use-conversation-turn';
import styles from './conversation-turn-view.module.scss';

const STAGE_LABEL: Record<ConversationStage, string> = {
  thinking: 'Pensando no pedido…',
  tool: 'Lendo os dados do projeto…',
  answering: 'Escrevendo a resposta…'
};

function ToolLine({
  tool,
  unchanged = false,
  motionKey
}: {
  tool: ConversationToolUse;
  unchanged?: boolean;
  /** Só no andamento do turno: a leitura que acabou de terminar entra com movimento. */
  motionKey?: string;
}) {
  const arrival = motionKey ? { 'data-read': '', 'data-motion-key': motionKey } : {};
  if (tool.status === 'completed')
    return (
      <li {...arrival}>
        Leu <strong>{tool.name}</strong>
        {tool.query ? ` por “${tool.query}”` : null}
        {unchanged
          ? ': sem mudança desde a última leitura nesta conversa'
          : tool.headline
            ? `: ${tool.headline}`
            : null}
      </li>
    );
  return (
    <li className={styles.missed} {...arrival}>
      {tool.status === 'denied' ? 'Não pôde ler' : 'Falhou ao ler'} <strong>{tool.name}</strong>
      {tool.query ? ` por “${tool.query}”` : null}
      {tool.errorCode ? ` (${tool.errorCode})` : null}
    </li>
  );
}

/**
 * O andamento do turno enquanto o motor trabalha: a etapa, cada leitura que já terminou e o texto que o modelo já escreveu.
 * O texto fica fora da região anunciada: um leitor de tela leria cada pedaço de novo; a resposta inteira chega na conversa.
 */
export function ConversationTurnProgress({
  stage,
  tools,
  preview = ''
}: {
  stage: ConversationStage;
  tools: readonly ConversationToolUse[];
  preview?: string;
}) {
  // Movimento com motivo (ver docs/redesign/movimento.md): a etapa que mudou reacende uma vez e cada leitura que o motor
  // concluiu entra uma vez. Nada gira nem pulsa enquanto espera: o texto da etapa já diz o que está acontecendo.
  const stageRef = useRef<HTMLParagraphElement>(null);
  const toolsRef = useRef<HTMLUListElement>(null);
  useChangeMotion(stageRef, stage, () => {
    changeIn(stageRef.current);
  });
  useArrivals(
    toolsRef,
    '[data-read]',
    tools.map((tool, index) => `${tool.capabilityId}-${index}`),
    (arrived) => {
      arriveIn(arrived);
    }
  );

  return (
    <div className={styles.progress}>
      <div className={styles.progress} role="status" aria-live="polite">
        <p className={styles.stage} ref={stageRef}>
          {STAGE_LABEL[stage]}
        </p>
        {tools.length > 0 ? (
          <ul className={styles.tools} aria-label="Leituras deste turno" ref={toolsRef}>
            {tools.map((tool, index) => (
              <ToolLine key={`${tool.capabilityId}-${index}`} tool={tool} motionKey={`${tool.capabilityId}-${index}`} />
            ))}
          </ul>
        ) : null}
      </div>
      {preview ? (
        <p className={styles.preview} data-testid="conversation-preview">
          {preview}
        </p>
      ) : null}
    </div>
  );
}

/** As leituras de uma resposta, do turno que acabou de terminar ou de uma mensagem que a conversa guardou. */
export function ConversationReads({
  tools,
  unchanged
}: {
  tools: readonly ConversationToolUse[];
  /** Posições das leituras de estado que repetem a última desta conversa: dizem só que nada mudou. */
  unchanged?: ReadonlySet<number>;
}) {
  return (
    <ul className={styles.tools} aria-label="O que o Spock leu">
      {tools.map((tool, index) => (
        <ToolLine key={`${tool.capabilityId}-${index}`} tool={tool} unchanged={unchanged?.has(index)} />
      ))}
    </ul>
  );
}

/** O que o Spock leu para responder, com o modelo e o custo: a resposta é do modelo, os dados são do motor. */
export function ConversationTurnDetails({
  turn,
  unchanged
}: {
  turn: ConversationTurn;
  unchanged?: ReadonlySet<number>;
}) {
  return (
    <div className={styles.details}>
      {turn.limited ? <p>O turno parou num limite de leituras; a resposta usa só o que foi lido até ali.</p> : null}
      {turn.tools.length > 0 ? (
        <ConversationReads tools={turn.tools} unchanged={unchanged} />
      ) : (
        <p>Respondeu sem ler dados do projeto.</p>
      )}
      <p className={styles.meta}>
        {turn.model ? `Modelo ${turn.model}` : 'Modelo não informado'} · {turn.inputTokens} tokens de entrada,{' '}
        {turn.outputTokens} de saída
      </p>
    </div>
  );
}
