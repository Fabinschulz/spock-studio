import { AppIcon, CatalogCard, Disclosure, EmptyState, PageSection, StatusChip } from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import type { RoutineStepOption, RoutineTemplate } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useMemo } from 'react';

import { groupTemplates, stepNames } from '../domain/categories';
import styles from '../routines-page.module.scss';

export function TemplateCatalog({
  templates,
  steps,
  busy,
  onUse
}: {
  templates: RoutineTemplate[];
  steps: RoutineStepOption[];
  busy: boolean;
  onUse: (template: RoutineTemplate) => void;
}) {
  const { t } = useLocale();
  const groups = useMemo(() => groupTemplates(templates, steps), [templates, steps]);
  const byCapability = useMemo(() => new Map(steps.map((step) => [step.capabilityId, step])), [steps]);

  if (templates.length === 0) {
    return <EmptyState title={t('routines.templatesEmpty')}>{t('routines.templatesEmptyHint')}</EmptyState>;
  }

  return (
    <div className={styles.catalog}>
      {groups.map((group) => (
        <PageSection
          key={group.category.id}
          title={group.category.label}
          description={t('routines.categoryCount', { count: String(group.templates.length) })}
        >
          <ul className={styles.cardList}>
            {group.templates.map((template) => {
              const names = stepNames(template, byCapability);
              return (
                <li key={template.id} className={styles.cardItem}>
                  <CatalogCard
                    icon={<AppIcon name={group.category.icon} size="inherit" />}
                    iconTone={group.category.tone}
                    title={template.name}
                    description={template.description}
                    badge={
                      <StatusChip tone="neutral">
                        {t('routines.stepCount', { count: String(template.steps.length) })}
                      </StatusChip>
                    }
                    action={
                      <Button
                        type="button"
                        variant="outlined"
                        color="inherit"
                        size="small"
                        disabled={busy}
                        onClick={() => onUse(template)}
                      >
                        {t('routines.useTemplate')}
                      </Button>
                    }
                  >
                    <Disclosure summary={t('routines.templateSteps')}>
                      <ol className={styles.stepPreview}>
                        {names.map((name, index) => (
                          <li key={`${template.id}-${index}`}>{name}</li>
                        ))}
                      </ol>
                    </Disclosure>
                  </CatalogCard>
                </li>
              );
            })}
          </ul>
        </PageSection>
      ))}
    </div>
  );
}
