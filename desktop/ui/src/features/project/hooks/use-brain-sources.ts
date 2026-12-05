import { errorMessage, type EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback, useEffect, useRef, useState } from 'react';

import type { MapModule } from '../domain/brain/brain-adapter';
import { readBrainContext } from '../service/brain-api';
import { readKnowledgeGraph } from '../service/project-api';

const NO_MODULES: ReadonlyMap<string, MapModule> = new Map();

/**
 * As leituras do mapa da cena: a visão geral e o que o registro, a biblioteca e as decisões acrescentam, lidas de novo quando o
 * índice muda (`token`), e os módulos que a pessoa abriu, cada um lido uma vez ao abrir. Abrir é a única leitura sob demanda:
 * o motor só devolve os arquivos de um módulo quando alguém o pede.
 */
export function useBrainSources(client: EngineClient, projectId: string, token: string) {
  // `token` só chaveia as leituras: quando o índice muda, elas rodam de novo, embora os pedidos não o levem.
  /* eslint-disable react-hooks/exhaustive-deps -- `token` é a chave da releitura */
  const overview = useAsyncResource(
    useCallback(() => readKnowledgeGraph(client, projectId), [client, projectId, token]),
    { keepPrevious: true }
  );
  const context = useAsyncResource(
    useCallback(() => readBrainContext(client, projectId), [client, projectId, token]),
    { keepPrevious: true }
  );
  /* eslint-enable react-hooks/exhaustive-deps */

  const [opened, setOpened] = useState<{ token: string; modules: ReadonlyMap<string, MapModule> }>({
    token,
    modules: NO_MODULES
  });
  const [opening, setOpening] = useState<ReadonlySet<string>>(new Set());
  const [openError, setOpenError] = useState<string | null>(null);
  const [trimmed, setTrimmed] = useState<string | null>(null);
  const current = useRef(token);
  useEffect(() => {
    current.current = token;
  }, [token]);

  // Módulos abertos num índice antigo não valem para o novo: os arquivos podem ter mudado.
  const modules = opened.token === token ? opened.modules : NO_MODULES;

  const open = useCallback(
    async (moduleId: string) => {
      if (modules.has(moduleId) || opening.has(moduleId)) return;
      setOpening((set) => new Set(set).add(moduleId));
      setOpenError(null);
      setTrimmed(null);
      try {
        const answer = await readKnowledgeGraph(client, projectId, moduleId);
        if (current.current !== token) return;
        if (answer.state !== 'read' || answer.module === null) {
          setOpenError(`O índice não trouxe os arquivos de ${moduleId}.`);
          return;
        }
        const detail = answer.module;
        setOpened((state) => ({
          token,
          modules: new Map(state.token === token ? state.modules : NO_MODULES).set(moduleId, detail)
        }));
      } catch (cause) {
        setOpenError(errorMessage(cause, `Não foi possível ler os arquivos de ${moduleId}.`));
      } finally {
        setOpening((set) => {
          const next = new Set(set);
          next.delete(moduleId);
          return next;
        });
      }
    },
    [client, projectId, token, modules, opening]
  );

  const close = useCallback(
    (moduleId: string) =>
      setOpened((state) => {
        const next = new Map(state.token === token ? state.modules : NO_MODULES);
        next.delete(moduleId);
        return { token, modules: next };
      }),
    [token]
  );

  /** A cena passou do teto: recolhe o módulo aberto há mais tempo (o `Map` guarda a ordem de abertura) e diz qual. */
  const trim = useCallback(() => {
    const [oldest] = modules.keys();
    if (oldest === undefined) return;
    close(oldest);
    setTrimmed(oldest);
  }, [modules, close]);

  return { overview, context, modules, opening, openError, trimmed, open, close, trim };
}

export type BrainSourcesState = ReturnType<typeof useBrainSources>;
