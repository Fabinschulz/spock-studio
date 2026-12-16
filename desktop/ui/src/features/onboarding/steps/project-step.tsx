import { createIntegrationApi } from '@/features/integrations';
import { readDiscovery, readHarness, readKnowledge } from '@/features/project';
import { useProjectSelectionContext } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, LoadingState } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import { projectFacts } from '../domain/project-facts';
import styles from '../onboarding.module.scss';

const settle = <T,>(result: PromiseSettledResult<T>): T | null => (result.status === 'fulfilled' ? result.value : null);

function ProjectFacts({ client, projectId }: { client: EngineClient; projectId: string }) {
  const load = useCallback(async () => {
    const [discovery, harness, knowledge, integrations] = await Promise.allSettled([
      readDiscovery(client, projectId),
      readHarness(client, projectId),
      readKnowledge(client, projectId),
      createIntegrationApi(client).integrations(projectId)
    ]);
    return projectFacts({
      discovery: settle(discovery),
      harness: settle(harness),
      knowledge: settle(knowledge),
      integrations: settle(integrations)
    });
  }, [client, projectId]);
  const facts = useAsyncResource(load);

  if (facts.status !== 'ready') return <LoadingState>Lendo o projeto…</LoadingState>;
  return (
    <dl className={styles.facts} aria-label="O que o Spock leu do projeto">
      {facts.value.map((fact) => (
        <div key={fact.id} className={styles.fact}>
          <dt>{fact.label}</dt>
          <dd>{fact.value ?? 'Não foi possível ler agora'}</dd>
        </div>
      ))}
    </dl>
  );
}

/** O projeto é opcional: perguntas gerais e a configuração das conexões não dependem dele. */
export function ProjectStep({ client, engineReady }: { client: EngineClient; engineReady: boolean }) {
  const { selected, recents, busy, error, pick, openRecent } = useProjectSelectionContext();
  const available = recents.filter((project) => project.available && project.id !== selected?.recentId).slice(0, 4);

  return (
    <>
      {selected ? (
        <section className={styles.block} aria-label="Projeto escolhido">
          <p className={styles.lead}>
            <strong>{selected.displayName}</strong> <span className={styles.muted}>{selected.displayPath}</span>
          </p>
          {engineReady ? (
            <ProjectFacts key={selected.projectId} client={client} projectId={selected.projectId} />
          ) : null}
        </section>
      ) : (
        <p className={styles.lead}>Escolha a pasta do projeto em que você trabalha, ou deixe para depois.</p>
      )}
      <div className={styles.actions}>
        <Button type="button" variant={selected ? 'outlined' : 'contained'} disabled={busy} onClick={() => void pick()}>
          {selected ? 'Escolher outra pasta' : 'Escolher a pasta do projeto'}
        </Button>
      </div>
      {available.length > 0 ? (
        <section className={styles.block} aria-label="Abertos recentemente">
          <p className={styles.muted}>Abertos recentemente</p>
          <ul className={styles.list}>
            {available.map((project) => (
              <li key={project.id}>
                <Button type="button" variant="text" disabled={busy} onClick={() => void openRecent(project.id)}>
                  {project.displayName}
                </Button>
              </li>
            ))}
          </ul>
        </section>
      ) : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
    </>
  );
}
