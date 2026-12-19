import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField, SelectInput } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { AssessmentView } from '@/shared/schema';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import { DEFAULT_KIND, ENVIRONMENT_KINDS, splitLines } from '../../domain/labels';
import { createAssessment } from '../../service/assessment-api';
import styles from './workspace.module.scss';
import commonStyles from '../common/common.module.scss';

interface NewAssessmentFormProps {
  client: EngineClient;
  projectId: string;
  onCreated: (view: AssessmentView) => void;
}

const noSpell = { spellCheck: false } as const;

/**
 * Cria a avaliação: o ambiente onde a aplicação roda e as origens que ela pode falar. O motor confere o endereço pela
 * guarda de rede antes de gravar qualquer coisa; esta tela só repete o motivo da recusa.
 */
export function NewAssessmentForm({ client, projectId, onCreated }: NewAssessmentFormProps) {
  const [kind, setKind] = useState<string>(DEFAULT_KIND);
  const [baseUrl, setBaseUrl] = useState('');
  const [allowed, setAllowed] = useState('');
  const [readOnly, setReadOnly] = useState('');
  const [allowPrivate, setAllowPrivate] = useState(false);
  const [touched, setTouched] = useState(false);
  const action = useAction(() => undefined);

  const missingUrl = baseUrl.trim() === '';

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (missingUrl) return;
    let created: AssessmentView | null = null;
    await action.run(async () => {
      created = await createAssessment(client, projectId, {
        kind,
        baseUrl: baseUrl.trim(),
        allowedOrigins: splitLines(allowed),
        readOnlyOrigins: splitLines(readOnly),
        allowPrivateNetwork: allowPrivate
      });
    }, 'Não foi possível criar a avaliação.');
    if (created) onCreated(created);
  };

  return (
    <form className={commonStyles.stack} onSubmit={(event) => void submit(event)} aria-label="Nova avaliação">
      <div className={styles.form}>
        <h2 className={styles.header}>Nova avaliação</h2>
        <p className={commonStyles.muted}>
          Informe onde a aplicação está rodando. O Spock confere o endereço antes de guardar e só avalia o que você
          autorizar aqui. Produção não é um ambiente aceito.
        </p>

        <div className={commonStyles.fields}>
          <SelectInput
            label="Onde a aplicação roda"
            fullWidth
            value={kind}
            onChange={(event) => setKind(String(event.target.value))}
            options={ENVIRONMENT_KINDS.map((item) => ({ label: item.label, value: item.value }))}
          />
          <InputField
            label="Endereço da aplicação"
            fullWidth
            value={baseUrl}
            error={touched && missingUrl}
            helperText={
              touched && missingUrl
                ? 'Informe o endereço, como http://localhost:3000.'
                : 'Sem consulta nem fragmento (nada depois de ? ou #): é onde um token costuma viajar.'
            }
            onChange={(event) => setBaseUrl(event.target.value)}
            slotProps={{ htmlInput: { ...noSpell, placeholder: 'http://localhost:3000' } }}
          />
          <InputField
            label="Outras origens que a aplicação pode usar"
            fullWidth
            multiline
            minRows={2}
            value={allowed}
            helperText="Uma por linha: uma API em outra porta ou um provedor de login. Fora desta lista, nada é acessado."
            onChange={(event) => setAllowed(event.target.value)}
            slotProps={{ htmlInput: noSpell }}
          />
          <InputField
            label="Origens só de leitura"
            fullWidth
            multiline
            minRows={2}
            value={readOnly}
            helperText="Uma por linha: a aplicação pode consultar, e nada pode ser escrito ali."
            onChange={(event) => setReadOnly(event.target.value)}
            slotProps={{ htmlInput: noSpell }}
          />
          <Checkbox
            label="Autorizo acessar a rede interna"
            checked={allowPrivate}
            onChange={(_, checked) => setAllowPrivate(checked)}
          />
        </div>

        {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}

        <div className={commonStyles.actions}>
          <Button type="submit" variant="contained" disabled={action.busy}>
            {action.busy ? 'Conferindo o endereço…' : 'Criar avaliação'}
          </Button>
        </div>
      </div>
    </form>
  );
}
