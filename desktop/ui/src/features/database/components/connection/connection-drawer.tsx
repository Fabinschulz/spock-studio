import { Disclosure, InlineNotice } from '@/shared/components';
import type { DatabaseCheck, DatabaseOverview } from '@/shared/schema';
import { Button, Drawer } from '@mariliz/ui-kit';
import { useRef, type FormEvent } from 'react';

import { isNetwork, type ConnectionForm, type FieldName, type FormErrors } from '../../domain/connection-form';
import { ConnectionFields } from './connection-fields';
import styles from './connection-drawer.module.scss';
import { ConnectionTestResult } from './connection-test-result';

/** `save` só grava; `test` grava e confere o endereço em seguida, sem fechar o painel. */
export type SubmitMode = 'save' | 'test';

interface ConnectionDrawerProps {
  open: boolean;
  overview: DatabaseOverview;
  form: ConnectionForm;
  errors: FormErrors;
  editing: boolean;
  saving: boolean;
  /** A conferência de depois do "Testar conexão" está rodando. */
  testing: boolean;
  /** O resultado dessa conferência, enquanto os campos continuam como foram salvos. */
  check: DatabaseCheck | null;
  /** O motor recusou ou falhou: o painel continua aberto, com o que a pessoa digitou. */
  error: string | null;
  onChange: (patch: Partial<ConnectionForm>) => void;
  onTouch: (field: FieldName) => void;
  onSubmit: (mode: SubmitMode) => void;
  onClose: () => void;
}

/**
 * A senha vai do campo ao motor e dele ao cofre do sistema. Nada disso é gravado no projeto, no Git ou em arquivo, e a
 * tela nunca recebe a senha de volta.
 */
function SafetyNotes() {
  return (
    <Disclosure summary="Como o Spock trata o banco">
      <ul className={styles.plainList} aria-label="Como o Spock trata o banco">
        <li>
          A senha vai para o cofre do sistema. Ela não é gravada no projeto, no Git nem em arquivo, e o Spock não a
          mostra de volta.
        </li>
        <li>
          O endereço, o banco e o usuário ficam na pasta de dados do Spock. O projeto recebe só a declaração do banco,
          sem nenhuma credencial.
        </li>
        <li>
          O SQLite é um arquivo dentro do projeto: não tem senha nem passa pelo cofre. O Spock só guarda o caminho dele.
        </li>
        <li>
          A IDE só faz consultas (leitura), com limite de linhas por resposta. Nunca grava no banco. Prefira um usuário
          só de leitura.
        </li>
      </ul>
    </Disclosure>
  );
}

/** Cadastro e edição de uma conexão, em painel lateral: a lista e o trabalho continuam à vista por trás. */
export function ConnectionDrawer({
  open,
  overview,
  form,
  errors,
  editing,
  saving,
  testing,
  check,
  error,
  onChange,
  onTouch,
  onSubmit,
  onClose
}: ConnectionDrawerProps) {
  const formRef = useRef<HTMLFormElement>(null);
  const network = isNetwork(form.engine);
  const locked = saving || testing || overview.stableId === null;
  // O SQLite não tem senha: o cofre só faz falta para os campos dos bancos de rede.
  const networkLocked = locked || !overview.vaultAvailable;
  const blocked = network ? networkLocked : locked;
  const busy = saving || testing;

  const submit = (mode: SubmitMode) => {
    if (busy) return;
    onSubmit(mode);
    // O erro só aparece depois do envio: o foco vai ao primeiro campo que precisa de atenção.
    requestAnimationFrame(() => formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
  };

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();
    submit(network ? 'test' : 'save');
  };

  return (
    <Drawer
      anchor="right"
      open={open}
      onClose={busy ? undefined : onClose}
      title={editing ? `Editar ${form.id}` : 'Nova conexão'}
      description="PostgreSQL, MySQL, MariaDB e SQL Server (por rede) e SQLite (um arquivo dentro do projeto)."
    >
      <form ref={formRef} className={styles.form} aria-label="Credenciais do banco" noValidate onSubmit={handleSubmit}>
        <SafetyNotes />

        <ConnectionFields
          form={form}
          errors={errors}
          editing={editing}
          locked={locked}
          networkLocked={networkLocked}
          onChange={onChange}
          onTouch={onTouch}
        />

        {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
        <ConnectionTestResult check={check} testing={testing} />

        <div className={styles.footer}>
          {network ? (
            <>
              <Button
                type="submit"
                variant="contained"
                disabled={busy || blocked}
                title="Salva a conexão neste computador e confere se o endereço responde"
              >
                {testing ? 'Testando…' : saving ? 'Salvando…' : 'Testar conexão'}
              </Button>
              <Button type="button" variant="outlined" disabled={busy || blocked} onClick={() => submit('save')}>
                Salvar
              </Button>
            </>
          ) : (
            <Button type="submit" variant="contained" disabled={busy || blocked}>
              {saving ? 'Salvando…' : 'Salvar'}
            </Button>
          )}
          <Button type="button" variant="text" disabled={busy} onClick={onClose}>
            {check ? 'Concluir' : 'Cancelar'}
          </Button>
        </div>
      </form>
    </Drawer>
  );
}
