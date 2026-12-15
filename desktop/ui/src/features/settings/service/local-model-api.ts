import type { EngineClient } from '@/shared/api';
import { localModelsStatusSchema, type LocalModelsStatus } from '@/shared/schema';

/** Toda ação devolve o estado inteiro: a tela nunca precisa montar o resultado por conta própria. */
export type LocalModelApi = {
  status(): Promise<LocalModelsStatus>;
  /** Volta já: o download roda no motor e o andamento vem em `status`. */
  pull(model: string): Promise<LocalModelsStatus>;
  cancel(model: string): Promise<LocalModelsStatus>;
  remove(model: string): Promise<LocalModelsStatus>;
  /** Nulo deixa de usar o modelo local. */
  activate(model: string | null): Promise<LocalModelsStatus>;
  setAiProfile(profile: string): Promise<LocalModelsStatus>;
};

export function createLocalModelApi(client: EngineClient): LocalModelApi {
  return {
    status: () => client.request('localmodel.status', {}, localModelsStatusSchema),
    pull: (model) => client.request('localmodel.pull', { model }, localModelsStatusSchema),
    cancel: (model) => client.request('localmodel.cancel', { model }, localModelsStatusSchema),
    remove: (model) => client.request('localmodel.remove', { model }, localModelsStatusSchema),
    activate: (model) =>
      client.request('localmodel.activate', model === null ? {} : { model }, localModelsStatusSchema),
    setAiProfile: (profile) => client.request('localmodel.setAiProfile', { profile }, localModelsStatusSchema)
  };
}
