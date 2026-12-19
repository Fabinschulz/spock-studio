import type { EngineClient } from '@/shared/api';
import type { Discovery } from '@/shared/schema';

import type { ProjectProfile } from '../../hooks/use-project-profile';
import styles from '../../project-page.module.scss';
import { AiEnvironmentsSection } from './ai-environments-section';
import { IdeToolsSection } from './ide-tools-section';
import { LinkedToolsSection } from './linked-tools-section';

/** Tudo o que liga o projeto ao que está fora dele: as ferramentas de IA, os serviços externos e os ambientes detectados. */
export function IntegrationsTab({
  client,
  projectId,
  discovery,
  profile
}: {
  client: EngineClient;
  projectId: string;
  discovery: Discovery;
  profile: ProjectProfile;
}) {
  return (
    <>
      <IdeToolsSection client={client} projectId={projectId} />
      <div className={styles.pair}>
        <LinkedToolsSection profile={profile} />
        <AiEnvironmentsSection discovery={discovery} />
      </div>
    </>
  );
}
