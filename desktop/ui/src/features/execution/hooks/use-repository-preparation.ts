import { errorMessage, type EngineClient } from '@/shared/api';
import type {
  BaseBranchOptions,
  GitHubCatalog,
  PreparationDecision,
  PreparationOutcome,
  PreparedWorkspace,
  RepositoryResolution
} from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import { applyDecision, keepFirstResult } from '../domain/repository-preparation';
import {
  listGitHubRepositories,
  prepareRepository,
  resolveRepository,
  type PrepareOptions,
  type RepositoryChoices
} from '../service/repository-api';

export type RepositoryPreparationState =
  /** Ainda não é hora de ler: a conferência "Antes de começar" não liberou a tarefa. */
  | { status: 'idle' }
  | { status: 'resolving' }
  | { status: 'resolved'; resolution: RepositoryResolution; bases: BaseBranchOptions | null }
  | { status: 'preparing' }
  | { status: 'done'; outcome: PreparationOutcome }
  | { status: 'failed'; message: string };

export type CatalogState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'loaded'; catalog: GitHubCatalog }
  | { status: 'failed'; message: string };

interface Options {
  /** O projeto já selecionado na tela; vazio quando só se sabe a tarefa. */
  projectId: string | null;
  /** O texto da tarefa, para o motor achar o projeto entre os que o Spock já conhece. */
  hint: string;
  branch: string;
  /** Só pergunta ao motor quando a pessoa abre a entrega e a conferência prévia libera a tarefa. */
  enabled: boolean;
  /**
   * O pedido ao agente. Com o caminho do ambiente, passa a mandar trabalhar nele; com a base escolhida, a abrir o PR contra
   * ela (nulo quando vale a regra padrão e o ambiente ainda não existe).
   */
  briefFor: (workspacePath: string | null, baseBranch: string | null) => string;
  /** O ambiente ficou pronto (criado ou retomado). */
  onReady?: (workspace: PreparedWorkspace) => void;
}

/**
 * A preparação do repositório da tarefa. Ler é automático (`repo.resolve` não cria nada); criar é sempre um gesto da
 * pessoa (`prepare`). As escolhas dela (outro endereço, a base, o projeto) ficam aqui e vão em cada chamada seguinte. Baixar
 * submódulos e LFS (`PrepareOptions`) vale só para a chamada em que a pessoa pediu: o cartão é quem lembra e repassa.
 */
export function useRepositoryPreparation(client: EngineClient, options: Options) {
  const { projectId, hint, branch, enabled, briefFor, onReady } = options;
  const [choices, setChoices] = useState<RepositoryChoices>({});
  const [state, setState] = useState<RepositoryPreparationState>({ status: enabled ? 'resolving' : 'idle' });
  const [catalog, setCatalog] = useState<CatalogState>({ status: 'idle' });
  const latest = useRef({ briefFor, onReady });
  const phase = useRef(state.status);
  useEffect(() => {
    latest.current = { briefFor, onReady };
    phase.current = state.status;
  });

  const target = useCallback(
    (extra: RepositoryChoices): RepositoryChoices => {
      const merged = { ...choices, ...extra };
      // Um endereço escolhido substitui o projeto selecionado; sem ele, vale o projeto da tela.
      return merged.url ? { ...merged, projectId: undefined } : { projectId: projectId ?? undefined, ...merged, hint };
    },
    [choices, projectId, hint]
  );

  // Só o alvo (projeto, endereço, texto) muda o que se lê; a base escolhida não.
  const { projectId: id, url, hint: text } = target({});
  const readKey = `${id ?? ''}|${url ?? ''}|${text ?? ''}`;
  useEffect(() => {
    // Depois de preparar, o resultado fica na tela até a pessoa trocar o endereço (que volta a `resolving`).
    if (!enabled || phase.current === 'preparing' || phase.current === 'done') return;
    let active = true;
    setState({ status: 'resolving' });
    resolveRepository(client, { projectId: id, url, hint: text }).then(
      ({ resolution, bases }) => {
        if (active) setState({ status: 'resolved', resolution, bases });
      },
      (cause) => {
        if (active) setState({ status: 'failed', message: errorMessage(cause, 'Não consegui ler o projeto agora.') });
      }
    );
    return () => {
      active = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- `readKey` resume id, url e text
  }, [client, enabled, readKey]);

  const prepare = useCallback(
    async (extra: RepositoryChoices = {}, options: PrepareOptions = {}) => {
      const next = target(extra);
      setChoices((previous) => ({ ...previous, ...extra }));
      setState({ status: 'preparing' });
      try {
        let outcome = await prepareRepository(
          client,
          branch,
          latest.current.briefFor(null, next.baseBranch ?? null),
          next,
          options
        );
        if (outcome.state === 'ready' && outcome.workspace) {
          // O caminho só existe depois de criar: o pedido guardado passa a mandar trabalhar nele. Repetir o preparo
          // retoma o mesmo ambiente; se esta segunda chamada falhar, o ambiente continua pronto.
          const { workingDirectory: path, baseBranch } = outcome.workspace;
          // Sem `options`: retomar não baixa nada novo. O resultado que a pessoa vê é o da primeira chamada (criado agora).
          const first = outcome;
          outcome = await prepareRepository(client, branch, latest.current.briefFor(path, baseBranch), next).then(
            (second) => keepFirstResult(first, second),
            () => first
          );
          if (outcome.workspace) latest.current.onReady?.(outcome.workspace);
        }
        setState({ status: 'done', outcome });
      } catch (cause) {
        setState({ status: 'failed', message: errorMessage(cause, 'Não foi possível preparar o ambiente.') });
      }
    },
    [client, branch, target]
  );

  /** A pessoa respondeu a uma pergunta do motor (qual projeto, qual base): vale na hora e repete o preparo. */
  const decide = useCallback(
    (decision: PreparationDecision, value: string, options: PrepareOptions = {}) =>
      prepare(applyDecision(decision, value, {}), options),
    [prepare]
  );

  /** O endereço de outro repositório. Só troca o alvo e relê; criar continua sendo um gesto à parte. */
  const chooseRepository = useCallback((url: string) => {
    setState({ status: 'resolving' });
    setChoices((previous) => ({ ...previous, url: url.trim() }));
  }, []);

  const searchGitHub = useCallback(
    async (query: string) => {
      setCatalog({ status: 'loading' });
      try {
        setCatalog({ status: 'loaded', catalog: await listGitHubRepositories(client, query) });
      } catch (cause) {
        setCatalog({ status: 'failed', message: errorMessage(cause, 'Não consegui listar os repositórios.') });
      }
    },
    [client]
  );

  return { state, catalog, prepare, decide, chooseRepository, searchGitHub };
}
