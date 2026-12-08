import type { EngineClient } from '@/shared/api';
import { ConfirmGate, ErrorState, InlineNotice } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { SearchPreferences } from '@/shared/schema';
import { plural } from '@/shared/utils';
import { Button, Checkbox } from '@mariliz/ui-kit';
import { useCallback, useRef } from 'react';

import { clearSearchExecutions, setKeepQueryText } from '../../service/search-executions-api';
import styles from './search.module.scss';

interface SearchSettingsProps {
  client: EngineClient;
  projectId: string;
  preferences: SearchPreferences;
  stored: number;
  retention: number;
  /** Chamado depois de a preferência mudar. */
  onChanged: () => void;
  /** Chamado depois de o histórico ser apagado: a inspeção aberta deixa de existir. */
  onCleared: () => void;
}

/** O que o registro guarda, onde, por quanto tempo, e as duas escolhas da pessoa: guardar o texto e apagar o histórico. */
export function SearchSettings({
  client,
  projectId,
  preferences,
  stored,
  retention,
  onChanged,
  onCleared
}: SearchSettingsProps) {
  const title = useRef<HTMLHeadingElement>(null);
  // Sem buscas o botão de apagar fica desligado e não segura o foco: ele vai para o título, ou cairia no início da página.
  const afterClear = useCallback(() => {
    onCleared();
    title.current?.focus();
  }, [onCleared]);
  const preference = useAction(onChanged);
  const clearing = useAction(afterClear);
  const busy = preference.busy || clearing.busy;

  return (
    <div className={styles.block}>
      <h3 ref={title} tabIndex={-1} className={styles.blockTitle}>
        O que fica guardado
      </h3>
      <p className={styles.note}>
        Cada busca fica num arquivo na pasta de dados do Spock Studio, neste computador: nada vai para o projeto nem
        para fora da máquina. Ficam as {retention} buscas mais recentes do projeto; as mais antigas saem sozinhas. O
        corpo dos trechos nunca é guardado, o texto da consulta é cortado em 300 caracteres e o que tem cara de segredo
        é trocado por uma marca.
      </p>
      <Checkbox
        label="Guardar o texto das consultas"
        description="Desligado, as próximas buscas ficam só com o tamanho, a impressão e os números. As que já estão guardadas não mudam."
        checked={preferences.keepQueryText}
        disabled={busy}
        onChange={(_, checked) =>
          void preference.run(
            () => setKeepQueryText(client, projectId, checked),
            'Não foi possível mudar a preferência.',
            {
              success: (saved) =>
                saved.keepQueryText
                  ? 'As próximas buscas guardam o texto da consulta.'
                  : 'As próximas buscas não guardam o texto da consulta.'
            }
          )
        }
      />
      <ConfirmGate
        label="Apagar histórico de buscas"
        confirmLabel="Apagar histórico"
        busy={busy}
        message={`${plural(stored, 'busca guardada sai', 'buscas guardadas saem')} deste computador e não há como desfazer. A preferência acima fica como está.`}
        onConfirm={() =>
          void clearing.run(() => clearSearchExecutions(client, projectId), 'Não foi possível apagar o histórico.', {
            success: (removed) => `${plural(removed, 'busca apagada', 'buscas apagadas')}.`
          })
        }
      >
        {(ask) => (
          <div className={styles.settingsActions}>
            <Button type="button" variant="outlined" color="error" disabled={busy || stored === 0} onClick={ask}>
              {clearing.busy ? 'Apagando…' : 'Apagar histórico de buscas'}
            </Button>
            {stored === 0 ? <span className={styles.note}>Não há buscas guardadas para apagar.</span> : null}
          </div>
        )}
      </ConfirmGate>
      {preference.notice ? <InlineNotice tone="success">{preference.notice.text}</InlineNotice> : null}
      {clearing.notice ? <InlineNotice tone="success">{clearing.notice.text}</InlineNotice> : null}
      {preference.error ? <ErrorState>{preference.error}</ErrorState> : null}
      {clearing.error ? <ErrorState>{clearing.error}</ErrorState> : null}
    </div>
  );
}
