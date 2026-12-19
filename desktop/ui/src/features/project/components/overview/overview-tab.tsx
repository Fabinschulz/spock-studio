import { useModelConfigured } from '@/features/settings';
import type { EngineClient } from '@/shared/api';
import type { Discovery, RunSummary } from '@/shared/schema';

import { attentionFacts } from '../../domain/attention';
import { overviewNextStep } from '../../domain/next-step';
import { countManaged } from '../../domain/overview-summary';
import type { ProjectTab } from '../../domain/project-tabs';
import type { ProjectProfile } from '../../hooks/use-project-profile';
import styles from '../../project-page.module.scss';
import { RecentRunsPanel } from '../runs/run-panels';
import { AttentionPanel } from './attention-panel';
import { OverviewKpis } from './overview-kpis';
import { OverviewNextStepBanner } from './overview-next-step';
import { TechnologiesSection } from './technologies-section';

interface OverviewTabProps {
  client: EngineClient;
  discovery: Discovery;
  runs: readonly RunSummary[];
  profile: ProjectProfile;
  onOpenTab: (tab: ProjectTab) => void;
}

/** O estado do projeto de uma vez: o que fazer agora, os números, o que pede atenção, o que rodou e com o que ele é feito. */
export function OverviewTab({ client, discovery, runs, profile, onOpenTab }: OverviewTabProps) {
  const modelConfigured = useModelConfigured(client);
  const compatibility = profile.resource.status === 'ready' ? (profile.resource.value.compatibility ?? null) : null;
  const facts = attentionFacts({ discovery, compatibility, modelConfigured });

  return (
    <>
      <OverviewNextStepBanner step={overviewNextStep(countManaged(discovery), runs.length)} />
      <OverviewKpis discovery={discovery} runs={runs} onOpenTab={onOpenTab} />
      <div className={styles.pair}>
        <AttentionPanel
          facts={facts}
          pending={profile.resource.status === 'loading' || modelConfigured === null}
          onOpenTab={onOpenTab}
        />
        <RecentRunsPanel runs={runs} onSeeAll={() => onOpenTab('runs')} />
      </div>
      <TechnologiesSection profile={profile} />
    </>
  );
}
