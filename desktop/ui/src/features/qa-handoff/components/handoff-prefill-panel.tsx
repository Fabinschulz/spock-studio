import { InputField, SelectInput } from '@/shared/components';
import type { EngineClient } from '@/shared/api';
import { InlineNotice, SurfaceCard } from '@/shared/components/ui';
import { useAction } from '@/shared/hooks';
import type { AssessmentView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import { ENVIRONMENT_LABEL } from '../domain/labels';
import { rememberHandoffAssessment, type QaPrefill } from '../domain/prefill';
import { createAssessmentFromHandoff } from '../service/qa-handoff-api';
import styles from './handoff-prefill-panel.module.scss';

interface HandoffPrefillPanelProps {
  client: EngineClient;
  projectId: string;
  prefill: QaPrefill;
  /** Abre a avaliação criada na tela de Avaliações (o mesmo caminho do formulário de nova avaliação). */
  onCreated: (view: AssessmentView) => void;
}

const noSpell = { spellCheck: false } as const;

/**
 * "Veio da tarefa": cria a avaliação já com o ambiente recomendado e o rascunho do plano. O plano fica guardado como rascunho; a execução só roda
 * depois de a pessoa revisar e aprovar o plano na avaliação, como em qualquer avaliação. Nada é executado aqui e nenhuma credencial passa por aqui.
 */
export function HandoffPrefillPanel({ client, projectId, prefill, onCreated }: HandoffPrefillPanelProps) {
  const [kind, setKind] = useState<string>(prefill.kind);
  const [baseUrl, setBaseUrl] = useState(prefill.baseUrl);
  const [touched, setTouched] = useState(false);
  const [created, setCreated] = useState<{ view: AssessmentView; problem: string } | null>(null);
  const action = useAction(() => undefined);
  const executable = prefill.scenarios.filter((scenario) => scenario.executable).length;
  const missingUrl = baseUrl.trim() === '';

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (missingUrl) return;
    let outcome: Awaited<ReturnType<typeof createAssessmentFromHandoff>> | null = null;
    await action.run(async () => {
      outcome = await createAssessmentFromHandoff(
        client,
        projectId,
        { kind, baseUrl: baseUrl.trim() },
        prefill.draftPlan
      );
    }, 'Não foi possível criar a avaliação.');
    if (!outcome) return;
    const result = outcome as Awaited<ReturnType<typeof createAssessmentFromHandoff>>;
    rememberHandoffAssessment(projectId, prefill.branch, result.view.assessment.id);
    if (result.plan && !result.plan.accepted) {
      setCreated({
        view: result.view,
        problem: `O motor recusou o rascunho do plano: ${result.plan.problems.map((problem) => problem.message).join(' ')}`
      });
      return;
    }
    onCreated(result.view);
  };

  return (
    <SurfaceCard as="section" aria-label="Avaliação vinda da tarefa" className={styles.panel}>
      <form className={styles.form} onSubmit={(event) => void submit(event)}>
        <h2 className={styles.title}>Avaliação da tarefa{prefill.taskKey ? ` ${prefill.taskKey}` : ''}</h2>
        <p className={styles.note}>
          O ambiente e o rascunho do plano vêm do que a implementação mudou na branch <code>{prefill.branch}</code>.
          Você revisa o plano e o aprova na avaliação; nada roda antes disso.
        </p>

        <div className={styles.fields}>
          <SelectInput
            label="Onde a aplicação roda"
            fullWidth
            value={kind}
            onChange={(event) => setKind(String(event.target.value))}
            options={Object.entries(ENVIRONMENT_LABEL).map(([value, label]) => ({ value, label }))}
          />
          <InputField
            label="Endereço da aplicação"
            fullWidth
            value={baseUrl}
            error={touched && missingUrl}
            helperText={
              touched && missingUrl
                ? 'Informe o endereço, como http://localhost:3000.'
                : 'O Spock sugeriu pela porta declarada nos arquivos do projeto: confira antes de criar.'
            }
            onChange={(event) => setBaseUrl(event.target.value)}
            slotProps={{ htmlInput: { ...noSpell, placeholder: 'http://localhost:3000' } }}
          />
        </div>

        <p className={styles.detail}>
          {executable > 0
            ? `${executable} cenário${executable === 1 ? '' : 's'} entra${executable === 1 ? '' : 'm'} no rascunho do plano (abrir a tela e conferir o console).`
            : 'Nenhum cenário executável saiu da mudança: a avaliação nasce sem plano.'}
          {prefill.scenarios.length > executable
            ? ` Os ${prefill.scenarios.length - executable} critério(s) do ticket ficam como texto na tela da tarefa.`
            : ''}
        </p>
        {prefill.credentialNotes.map((note) => (
          <p key={note} className={styles.note}>
            {note} Informe o usuário e a senha na avaliação: ficam só na memória do motor.
          </p>
        ))}

        {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
        {created ? (
          <InlineNotice tone="warning" title="A avaliação foi criada, mas sem o rascunho">
            {created.problem} Abra a avaliação e escreva o plano.
          </InlineNotice>
        ) : null}

        <div className={styles.actions}>
          {created ? (
            <Button type="button" variant="contained" onClick={() => onCreated(created.view)}>
              Abrir a avaliação criada
            </Button>
          ) : (
            <Button type="submit" variant="contained" disabled={action.busy}>
              {action.busy ? 'Conferindo o endereço…' : 'Criar avaliação com o rascunho'}
            </Button>
          )}
        </div>
      </form>
    </SurfaceCard>
  );
}
