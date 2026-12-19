import type { EngineClient } from '@/shared/api';
import type { Discovery } from '@/shared/schema';

import styles from '../../project-page.module.scss';
import { PolicySection } from '../harness/policy-section';
import { PermissionRulesSection } from './permission-rules-section';
import { SpecificationSection } from './specification-section';

/** O que governa o que o Spock e os agentes podem fazer aqui: a especificação, as aprovações automáticas e o hook de política. */
export function GovernanceTab({
  client,
  projectId,
  discovery
}: {
  client: EngineClient;
  projectId: string;
  discovery: Discovery;
}) {
  return (
    <>
      <div className={styles.pair}>
        <SpecificationSection specification={discovery.specification} />
        <PermissionRulesSection client={client} projectId={projectId} />
      </div>
      <PolicySection client={client} />
    </>
  );
}
