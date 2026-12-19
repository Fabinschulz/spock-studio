import type { EngineClient } from '@/shared/api';
import { AppIcon, EmptyPanel, PageSection, ResourceView } from '@/shared/components';
import { ConfirmAction, InlineNotice } from '@/shared/components/ui';
import { runningOn, useAction, useAsyncResource } from '@/shared/hooks';
import type { PermissionRule } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import {
  permissionRuleCoverageLabel,
  permissionRuleCreatedLabel,
  permissionRuleLabel,
  permissionRuleSkippedLabel,
  permissionRuleUsesLabel
} from '../../domain/permission-labels';
import styles from '../../project-page.module.scss';
import { readPermissionRules, revokePermissionRule } from '../../service/permission-api';

/**
 * As regras "sempre permitir" nascem na aprovação de uma ação proposta e valem só neste projeto, neste computador. Aqui só
 * se vê o que está valendo e se revoga; criar é sempre na aprovação, com a ação à vista.
 */
export function PermissionRulesSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const load = useCallback(() => readPermissionRules(client, projectId), [client, projectId]);
  const rules = useAsyncResource(load, { keepPrevious: true });
  const [revoking, setRevoking] = useState<PermissionRule | null>(null);
  const { busy, error, notice, running, run } = useAction(rules.reload);

  const revoke = async (rule: PermissionRule) => {
    setRevoking(null);
    await run(() => revokePermissionRule(client, projectId, rule.id), 'Não foi possível revogar a regra.', {
      name: 'revoke',
      target: rule.id,
      success: () => 'Regra revogada. As próximas ações desse tipo voltam a esperar a sua aprovação.'
    });
  };

  return (
    <PageSection
      variant="panel"
      title="Aprovações automáticas"
      description="Ações que você deixou em “sempre permitir” neste projeto. Cada uso fica na auditoria."
    >
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      {!error && notice ? <InlineNotice tone="success">{notice.text}</InlineNotice> : null}
      <ResourceView
        resource={rules}
        loading="Lendo as regras…"
        fallbackError="Não foi possível ler as regras deste projeto."
      >
        {(value) =>
          value.rules.length === 0 ? (
            <EmptyPanel compact icon={<AppIcon name="safe" size="lg" />} title="Nenhuma regra ainda">
              Toda ação proposta espera a sua aprovação. Para liberar um tipo de ação neste projeto, marque “Sempre
              permitir este tipo de ação neste projeto” ao aprovar uma.
            </EmptyPanel>
          ) : (
            <>
              <ul className={styles.rows} aria-label="Regras sempre permitir">
                {value.rules.map((rule) => (
                  <li key={rule.id} className={styles.row}>
                    <div>
                      <span className={styles.rowTitle}>{permissionRuleLabel(rule)}</span>
                      {permissionRuleCreatedLabel(rule.createdAt) ? (
                        <span className={styles.rowDetail}>{permissionRuleCreatedLabel(rule.createdAt)}</span>
                      ) : null}
                      <span className={styles.rowDetail}>{permissionRuleUsesLabel(rule.uses)}</span>
                      {permissionRuleSkippedLabel(rule.uses) ? (
                        <span className={styles.rowDetail}>{permissionRuleSkippedLabel(rule.uses)}</span>
                      ) : null}
                    </div>
                    <Button
                      type="button"
                      variant="text"
                      size="small"
                      disabled={busy}
                      aria-label={`Revogar a regra: ${permissionRuleLabel(rule)}`}
                      onClick={() => setRevoking(rule)}
                    >
                      {runningOn(running, rule.id) === 'revoke' ? 'Revogando…' : 'Revogar'}
                    </Button>
                  </li>
                ))}
              </ul>
              {permissionRuleCoverageLabel(value.usesSince, value.usesComplete) ? (
                <p className={styles.meta}>{permissionRuleCoverageLabel(value.usesSince, value.usesComplete)}</p>
              ) : null}
            </>
          )
        }
      </ResourceView>
      {revoking ? (
        <ConfirmAction
          label={`Revogar a regra: ${permissionRuleLabel(revoking)}`}
          confirmLabel="Revogar"
          cancelLabel="Manter"
          busy={busy}
          onConfirm={() => void revoke(revoking)}
          onCancel={() => setRevoking(null)}
        >
          As próximas ações desse tipo voltam a esperar a sua aprovação. Uma ação que esta regra já aprovou e que ainda
          não foi executada deixa de ser executada.
        </ConfirmAction>
      ) : null}
    </PageSection>
  );
}
