import { aiEnvironmentNames } from '@/features/configure-project';
import { Disclosure, InlineNotice } from '@/shared/components';
import { paths } from '@/shared/routing';
import type { RunResult } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useRef } from 'react';

import styles from './prepare-environment-notice.module.scss';
import { fileCount, hasHeldItems, type PrepareSummary } from '../../domain/prepare-summary';
import { usePrepareEnvironment } from '../../hooks/use-prepare-environment';
import type { EngineClient } from '@/shared/api';

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

function heldText(held: PrepareSummary['held']): string {
  const parts = [
    held.conflicts > 0 ? plural(held.conflicts, 'conflito com um arquivo seu', 'conflitos com arquivos seus') : null,
    held.removals > 0 ? plural(held.removals, 'remoção', 'remoções') : null,
    held.commands > 0 ? plural(held.commands, 'comando a instalar', 'comandos a instalar') : null
  ].filter(Boolean);
  return parts.join(', ');
}

function environmentsText(environments: readonly string[]): string {
  if (environments.length === 0) return '';
  return ` para ${environments.map((id) => aiEnvironmentNames[id] ?? id).join(', ')}`;
}

function resultTone(result: RunResult): 'success' | 'warning' {
  return result.outcome === 'completed' && result.changesApplied ? 'success' : 'warning';
}

function resultText(result: RunResult): string {
  if (result.rolledBack) return 'A gravação foi desfeita: nenhum arquivo do projeto ficou alterado.';
  const written = (result.files?.created.length ?? 0) + (result.files?.updated.length ?? 0);
  if (result.outcome === 'completed' && result.changesApplied)
    return `Pronto: ${plural(written, 'arquivo gravado', 'arquivos gravados')}. Dá para desfazer em Configurar, no histórico.`;
  if (result.outcome === 'completed_with_limitations' && result.changesApplied)
    return `${plural(written, 'arquivo gravado', 'arquivos gravados')}, com ressalvas: o Spock não conseguiu confirmar tudo.`;
  return 'A preparação não terminou. Veja o que aconteceu em Configurar antes de tentar de novo.';
}

interface PrepareEnvironmentNoticeProps {
  client: EngineClient;
  projectId: string;
  /** O ambiente foi gravado: quem mostra o resumo do projeto lê de novo. */
  onPrepared: () => void;
  /** Fecha o aviso depois do resultado. */
  onClose: () => void;
  /** A pessoa viu o que seria gravado e desistiu. */
  onDeclined?: () => void;
  /** O pedido que motivou o preparo continua sozinho depois de gravar: o aviso diz isso antes de a pessoa confirmar. */
  resumesRequest?: boolean;
  /** Cada vez que sobe, o aviso começa a ler o projeto sem esperar o clique: o pedido que o motivou já está na tela. */
  startSignal?: number;
}

/**
 * O aviso "as regras da IA ainda não foram preparadas", agora com o caminho curto: o Spock lê o projeto, mostra quais
 * arquivos entram e grava com um clique. Quem quer escolher o que muda segue para Configurar, que continua inteira.
 */
export function PrepareEnvironmentNotice({
  client,
  projectId,
  onPrepared,
  onClose,
  onDeclined,
  startSignal = 0,
  resumesRequest = false
}: PrepareEnvironmentNoticeProps) {
  const { state, start, confirm, cancel } = usePrepareEnvironment(client, projectId, onPrepared);
  // Só um aumento do sinal começa o preparo: o valor com que o aviso nasceu já foi tratado.
  const handledSignal = useRef(startSignal);
  useEffect(() => {
    if (startSignal === handledSignal.current) return;
    handledSignal.current = startSignal;
    if (state.status === 'idle') void start();
    // `start` e `state` mudam a cada leitura; só o sinal decide quando começar.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [startSignal]);
  const choose = (
    <Button variant="text" size="small" href={paths.configure}>
      Escolher o que muda
    </Button>
  );

  if (state.status === 'idle')
    return (
      <InlineNotice tone="info">
        <p>As regras da IA deste projeto ainda não foram preparadas.</p>
        <div className={styles.actions}>
          <Button variant="outlined" size="small" onClick={() => void start()}>
            Preparar agora
          </Button>
          {choose}
        </div>
      </InlineNotice>
    );

  if (state.status === 'planning')
    return (
      <InlineNotice tone="info">
        <p role="status">Lendo o projeto para ver o que preparar…</p>
      </InlineNotice>
    );

  if (state.status === 'applying')
    return (
      <InlineNotice tone="info">
        <p role="status">Gravando os arquivos do ambiente…</p>
      </InlineNotice>
    );

  if (state.status === 'error')
    return (
      <InlineNotice tone="warning">
        <p>{state.message}</p>
        <div className={styles.actions}>
          <Button variant="outlined" size="small" onClick={() => void start()}>
            Tentar de novo
          </Button>
          {choose}
        </div>
      </InlineNotice>
    );

  if (state.status === 'done')
    return (
      <InlineNotice tone={resultTone(state.result)}>
        <p role="status">{resultText(state.result)}</p>
        <div className={styles.actions}>
          <Button variant="outlined" size="small" onClick={onClose}>
            Fechar
          </Button>
          <Button variant="text" size="small" href={paths.configure}>
            Ver em Configurar
          </Button>
        </div>
      </InlineNotice>
    );

  const { summary, environments } = state;
  const count = fileCount(summary);
  const files = [...summary.creates, ...summary.updates];
  return (
    <InlineNotice tone="info">
      {count > 0 ? (
        <p>
          O Spock leu o projeto e vai gravar {plural(count, 'arquivo', 'arquivos')}
          {environmentsText(environments)}. Nada é gravado antes de você confirmar.
          {resumesRequest ? ' Depois de gravar, o seu pedido continua de onde parou.' : ''}
        </p>
      ) : (
        <p>O Spock leu o projeto e não há arquivo novo para gravar por este caminho.</p>
      )}
      {files.length > 0 ? (
        <Disclosure summary="Ver os arquivos">
          <ul className={styles.files}>
            {files.map((change) => (
              <li key={change.id}>
                <code>{change.path}</code>{' '}
                <span className={styles.kind}>{change.action === 'create' ? 'novo' : 'atualizado'}</span>
              </li>
            ))}
          </ul>
        </Disclosure>
      ) : null}
      {hasHeldItems(summary) ? (
        <p className={styles.held}>Ficam para a revisão em Configurar: {heldText(summary.held)}.</p>
      ) : null}
      <div className={styles.actions}>
        {count > 0 ? (
          <Button variant="contained" size="small" onClick={() => void confirm()}>
            {`Gravar ${plural(count, 'arquivo', 'arquivos')}`}
          </Button>
        ) : null}
        <Button
          variant="text"
          color="inherit"
          size="small"
          onClick={() => {
            cancel();
            onDeclined?.();
          }}
        >
          Agora não
        </Button>
        {choose}
      </div>
    </InlineNotice>
  );
}
