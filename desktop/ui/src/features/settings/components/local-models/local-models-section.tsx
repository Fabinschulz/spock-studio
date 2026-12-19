import { openExternalLink, type EngineClient } from '@/shared/api';
import {
  ErrorState,
  FilterChip,
  FilterChipRow,
  InlineNotice,
  LoadingState,
  PageSection,
  SelectInput
} from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useMemo, useState } from 'react';

import { LOCAL_CATEGORIES, formatBytes, visibleModels, type LocalCategory } from '../../domain/local-model-labels';
import { ENGINE_TARGET, useLocalModels } from '../../hooks/use-local-models';
import { createLocalModelApi } from '../../service/local-model-api';
import { ActionFeedback } from '../action-feedback';
import { LocalModelCard } from './local-model-card';
import styles from './local-models-section.module.scss';

export function LocalModelsSection({ client }: { client: EngineClient }) {
  const api = useMemo(() => createLocalModelApi(client), [client]);
  const {
    status,
    busy,
    loadError,
    reload,
    feedback,
    pull,
    cancel,
    remove,
    activate,
    deactivate,
    recheck,
    setAiProfile
  } = useLocalModels(api);
  const [category, setCategory] = useState<LocalCategory>('coding');

  return (
    <PageSection
      title="Modelos locais"
      description="Rodam neste computador: nada do projeto sai dele e não há chave nem custo por uso."
    >
      {status ? (
        <>
          {status.engine.available ? null : (
            <InlineNotice tone="warning" title="Motor local indisponível">
              <p className={styles.noticeText}>
                {status.engine.id === 'embedded'
                  ? 'O motor local do Spock (llama.cpp) não foi encontrado. Coloque o llama-server em native/llama-win-x64 ou use o script de instalação, depois verifique de novo.'
                  : `O Spock roda modelos locais pelo ${status.engine.name}. Instale e abra o ${status.engine.name}, depois verifique de novo: os modelos aparecem aqui prontos para instalar.`}
              </p>
              <div className={styles.noticeActions}>
                {status.engine.downloadUrl ? (
                  <Button type="button" onClick={() => void openExternalLink(status.engine.downloadUrl)}>
                    Instalar o {status.engine.name}
                  </Button>
                ) : null}
                <Button type="button" variant="outlined" disabled={busy} onClick={() => void recheck()}>
                  Verificar de novo
                </Button>
              </div>
              <ActionFeedback feedback={feedback} target={ENGINE_TARGET} />
            </InlineNotice>
          )}

          <FilterChipRow aria-label="Tipos de modelo local">
            {LOCAL_CATEGORIES.map((entry) => (
              <FilterChip
                key={entry.id}
                label={entry.label}
                selected={category === entry.id}
                onClick={() => setCategory(entry.id)}
              />
            ))}
          </FilterChipRow>

          {status.totalMemoryBytes > 0 ? (
            <p className={styles.machine}>
              Esta máquina: {formatBytes(status.totalMemoryBytes)} de memória
              {status.freeDiskBytes > 0 ? ` e ${formatBytes(status.freeDiskBytes)} livres em disco` : ''}.
            </p>
          ) : null}

          {status.ai ? (
            <div className={styles.aiHub}>
              <SelectInput
                label="Perfil do motor local"
                size="small"
                value={status.ai.profile}
                disabled={busy}
                onChange={(event) => void setAiProfile(String(event.target.value))}
                options={status.ai.profiles.map((profile) => ({
                  value: profile.id,
                  label: `${profile.label} (idle ${profile.idleSeconds}s)`
                }))}
              />
              <p className={styles.machine}>
                Depois de cada resposta, o modelo sai da memória em {status.ai.idleSeconds}s (perfil {status.ai.label}
                ).
              </p>
              <ActionFeedback feedback={feedback} target={ENGINE_TARGET} />
            </div>
          ) : null}

          <ul className={styles.models}>
            {visibleModels(status, category).map((model) => (
              <LocalModelCard
                key={model.ref}
                model={model}
                busy={busy}
                engineAvailable={status.engine.available}
                feedback={feedback}
                onPull={(entry) => void pull(entry.ref)}
                onCancel={(entry) => void cancel(entry.ref)}
                onRemove={(entry) => void remove(entry.ref, entry.name)}
                onActivate={(entry) => void activate(entry.ref, entry.name)}
                onDeactivate={(entry) => void deactivate(entry.ref)}
              />
            ))}
          </ul>
        </>
      ) : loadError ? (
        <ErrorState onRetry={reload}>{loadError}</ErrorState>
      ) : (
        <LoadingState>Procurando o motor local…</LoadingState>
      )}
    </PageSection>
  );
}
