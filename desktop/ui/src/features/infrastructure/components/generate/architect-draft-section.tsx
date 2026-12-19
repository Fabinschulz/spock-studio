import { AppIcon, Disclosure, InputField, PageSection, StatusChip } from '@/shared/components';
import { cn } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import type { GenerateFlow } from '../../hooks/use-generate-flow';
import styles from './generate.module.scss';

const MAX_NEED = 4000;
const MIN_NEED = 20;

const EXAMPLE =
  'Ex.: uma API de pedidos com banco relacional e uma fila para avisar o estoque. Ids da conta não vão para o modelo.';

/** O texto de apoio diz quanto falta antes de a proposta ficar disponível, em vez de só desligar o botão. */
function needHint(length: number): string {
  if (length === 0 || length >= MIN_NEED) return EXAMPLE;
  const missing = MIN_NEED - length;
  return `Descreva um pouco mais: ${missing === 1 ? 'falta 1 caractere' : `faltam ${missing} caracteres`} para propor.`;
}

/**
 * A IA do Spock propõe componentes e explica; os fatos da conta continuam os do formulário. Fica no documento mesmo
 * escondida, para a necessidade digitada não se perder ao trocar de nuvem e voltar.
 */
export function ArchitectDraftSection({ flow, hidden }: { flow: GenerateFlow; hidden: boolean }) {
  const { state, busy } = flow;
  const draft = state.draft;
  const length = state.need.trim().length;
  const failed = draft?.checks.filter((check) => !check.passed) ?? [];

  return (
    <div hidden={hidden}>
      <PageSection
        variant="panel"
        title="Com a IA do Spock"
        description="A IA sugere componentes e tamanhos; conta e rede continuam sendo as do formulário."
        action={<StatusChip tone="neutral">Usa o modelo configurado</StatusChip>}
      >
        <InputField
          label="O que o sistema precisa"
          multiline
          minRows={3}
          fullWidth
          value={state.need}
          disabled={busy}
          onChange={(event) => flow.dispatch({ type: 'need', need: event.target.value })}
          helperText={needHint(length)}
          slotProps={{ htmlInput: { maxLength: MAX_NEED } }}
        />
        <div className={styles.actions}>
          <Button
            type="button"
            variant="outlined"
            startIcon={<AppIcon name="intelligence" size="sm" />}
            disabled={busy || length < MIN_NEED}
            onClick={() => void flow.propose()}
          >
            {busy ? 'Propondo o desenho…' : 'Propor com IA'}
          </Button>
        </div>
        {draft?.notes ? (
          <div
            className={cn(styles.result, failed.length === 0 ? styles.resultSuccess : styles.resultWarning)}
            role="group"
            aria-label="Por que este desenho"
          >
            <div className={styles.resultHead}>
              {failed.length === 0 ? (
                <StatusChip tone="success">Desenho aplicado ao formulário</StatusChip>
              ) : (
                <StatusChip tone="warning">Falta completar</StatusChip>
              )}
              <span className={styles.path}>
                {draft.attempts} tentativa(s), {draft.inputTokens + draft.outputTokens} tokens
              </span>
            </div>
            <Disclosure summary="Serviços sugeridos">
              <ul className={styles.list}>
                {draft.notes.services.map((service) => (
                  <li key={service.name}>
                    <strong>{service.name}</strong>: {service.reason}
                  </li>
                ))}
              </ul>
            </Disclosure>
            <NoteList label="Riscos" items={draft.notes.risks} />
            <NoteList label="Alternativas" items={draft.notes.alternatives} />
            <NoteList label="Premissas" items={draft.notes.assumptions} />
            {failed.length > 0 ? (
              <NoteList label="Falta completar nos passos abaixo" items={failed.map((check) => check.description)} />
            ) : (
              <p className={styles.hint}>Confira conta, rede e componentes nos passos abaixo.</p>
            )}
          </div>
        ) : draft ? (
          <p className={styles.hint} role="status">
            A resposta da IA não veio no formato esperado. Monte o desenho à mão nos passos abaixo.
          </p>
        ) : null}
      </PageSection>
    </div>
  );
}

function NoteList({ label, items }: { label: string; items: readonly string[] }) {
  if (items.length === 0) return null;
  return (
    <Disclosure summary={label}>
      <ul className={styles.list}>
        {items.map((item) => (
          <li key={item}>{item}</li>
        ))}
      </ul>
    </Disclosure>
  );
}
