import { errorMessage } from '@/shared/api';
import {
  IDEA_STAGES,
  type IdeaDraft,
  type IdeaPlan,
  type IdeaSaveResult,
  type IdeaStage,
  type ProjectDesign
} from '@/shared/schema';
import { useCallback, useState } from 'react';

import { savedTheme, withTheme, type ThemeForm } from '../domain/theme-choice';
import type { ApprovedIdea, IdeaApi } from '../service/idea-api';

/** A análise do formato e as propostas de tema são calculadas pelo motor e só mostradas: o que a tela aprova e devolve não as leva junto. */
function withoutDerived<T extends Record<string, unknown>>(artifact: T): T {
  const rest = { ...artifact };
  delete rest.interfaceAnalysis;
  delete rest.themeProposals;
  delete rest.savedTheme;
  return rest as T;
}

export type IdeaBusy = 'drafting' | 'reading' | 'planning' | 'saving' | 'reverting' | null;

/** Quem escreveu as etapas: o modelo do Spock (modo Chave) ou o agente da sessão da pessoa (modo Sessão). */
export type IdeaSource = 'model' | 'session';

export interface IdeaFlowState {
  approved: ApprovedIdea;
  source: IdeaSource;
  /** O tema que a pessoa escolheu nesta tela; nulo até ela escolher. */
  theme?: ThemeForm | null;
  /** A última leitura do arquivo do agente, para dizer o que falta quando ele não serve. */
  design: ProjectDesign | null;
  drafts: Partial<Record<IdeaStage, IdeaDraft>>;
  plan: IdeaPlan | null;
  saved: IdeaSaveResult | null;
  reverted: boolean;
  busy: IdeaBusy;
  error: string | null;
}

// Uma etapa nova precisa somar ao que já estava, então ela pode devolver uma função do estado atual.
type Changes = Partial<IdeaFlowState> | ((current: IdeaFlowState) => Partial<IdeaFlowState>);

const EMPTY: IdeaFlowState = {
  approved: { idea: '' },
  source: 'model',
  design: null,
  drafts: {},
  plan: null,
  saved: null,
  reverted: false,
  busy: null,
  error: null
};

/** A primeira etapa ainda não aprovada; `null` quando as três já foram. */
export function nextStage(approved: ApprovedIdea): IdeaStage | null {
  return IDEA_STAGES.find((stage) => !approved[stage]) ?? null;
}

/**
 * Uma etapa por vez: só a próxima pode ser gerada, e aprovar só vale para o que passou nas verificações do motor. Mudar a
 * ideia depois de aprovar começa tudo de novo, porque as etapas seguintes partiram dela.
 */
export function useIdeaFlow(api: IdeaApi, projectId: string) {
  const [state, setState] = useState<IdeaFlowState>(EMPTY);

  const run = useCallback(async (busy: IdeaBusy, work: () => Promise<Changes>, fallback: string) => {
    setState((current) => ({ ...current, busy, error: null }));
    try {
      const changes = await work();
      setState((current) => ({
        ...current,
        ...(typeof changes === 'function' ? changes(current) : changes),
        busy: null
      }));
    } catch (cause) {
      setState((current) => ({ ...current, busy: null, error: errorMessage(cause, fallback) }));
    }
  }, []);

  const draft = useCallback(
    (stage: IdeaStage, approved: ApprovedIdea) =>
      run(
        'drafting',
        async () => {
          const result = await api.draft(projectId, stage, approved);
          return (current: IdeaFlowState) => ({ approved, drafts: { ...current.drafts, [stage]: result } });
        },
        'Não foi possível gerar esta etapa.'
      ),
    [api, projectId, run]
  );

  // O arquivo do agente traz as três etapas de uma vez; aprovar segue uma por vez, como no modo Chave. Ler de novo descarta
  // as aprovações, porque o agente pode ter mudado o arquivo; quando o arquivo sumiu ou deixou de servir, nada do que foi lido
  // antes vale mais, e a tela volta ao pedido para o agente, que diz o que falhou.
  const readDesign = useCallback(
    () =>
      run(
        'reading',
        async () => {
          const design = await api.readDesign(projectId);
          if (!design.found || !design.idea || design.checks.some((check) => !check.passed))
            return { ...EMPTY, design };
          const drafts: Partial<Record<IdeaStage, IdeaDraft>> = {};
          for (const stage of design.stages) {
            if (!stage.artifact) continue;
            drafts[stage.stage] = { ...stage, attempts: 0, inputTokens: 0, outputTokens: 0 };
          }
          return {
            ...EMPTY,
            design,
            source: 'session' as const,
            approved: { idea: design.idea, ...(design.scope ? { scope: design.scope } : {}) },
            drafts
          };
        },
        'Não foi possível ler o que o agente gravou.'
      ),
    [api, projectId, run]
  );

  const approve = useCallback((stage: IdeaStage) => {
    setState((current) => {
      const artifact = current.drafts[stage];
      if (!artifact?.valid || !artifact.artifact) return current;
      const theme = stage === 'architecture' ? (current.theme ?? savedTheme(artifact.artifact)) : null;
      const content = withoutDerived(artifact.artifact);
      return {
        ...current,
        approved: { ...current.approved, [stage]: theme ? withTheme(content, theme) : content }
      };
    });
  }, []);

  const chooseTheme = useCallback((theme: ThemeForm) => setState((current) => ({ ...current, theme })), []);

  const review = useCallback(
    () =>
      run(
        'planning',
        async () => ({ plan: await api.plan(projectId, state.approved) }),
        'Não foi possível montar os documentos.'
      ),
    [api, projectId, run, state.approved]
  );

  const save = useCallback(
    (plan: IdeaPlan) =>
      run(
        'saving',
        async () => {
          const snapshot = await api.save(projectId, state.approved, plan.planId);
          if (snapshot.result?.outcome !== 'completed') throw new Error(snapshot.result?.error ?? 'sem resultado');
          return { saved: snapshot.result, plan: null };
        },
        'Não foi possível gravar os documentos.'
      ),
    [api, projectId, run, state.approved]
  );

  const revert = useCallback(
    (saved: IdeaSaveResult) =>
      run(
        'reverting',
        async () => {
          await api.revert(projectId, saved.runId);
          return { saved: null, reverted: true };
        },
        'Não foi possível desfazer a gravação.'
      ),
    [api, projectId, run]
  );

  const restart = useCallback(() => setState(EMPTY), []);
  const cancelReview = useCallback(() => setState((current) => ({ ...current, plan: null })), []);

  return { state, draft, readDesign, approve, chooseTheme, review, save, revert, restart, cancelReview };
}
