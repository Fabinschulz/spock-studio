import { AppIcon, InputField, SelectInput } from '@/shared/components';
import { Checkbox } from '@mariliz/ui-kit';

import {
  DEFAULT_MAX_ROWS,
  defaultPortOf,
  ENGINES,
  engineLabel,
  isNetwork,
  MAX_ROWS_CEILING,
  slugifyId,
  splitHostPort,
  type ConnectionForm,
  type FieldName,
  type FormErrors
} from '../../domain/connection-form';
import styles from './connection-drawer.module.scss';
import { FormCard } from './form-card';

interface ConnectionFieldsProps {
  form: ConnectionForm;
  errors: FormErrors;
  editing: boolean;
  /** Nada se edita enquanto salva, ou sem o id estável do projeto. */
  locked: boolean;
  /** Os campos de rede também param quando o cofre do sistema não está disponível: não há onde guardar a senha. */
  networkLocked: boolean;
  onChange: (patch: Partial<ConnectionForm>) => void;
  onTouch: (field: FieldName) => void;
}

const noSpell = { spellCheck: false } as const;

/** Os grupos de campos de uma conexão, na ordem em que se preenche: quem é, onde está, como entra e o que limitar. */
export function ConnectionFields({
  form,
  errors,
  editing,
  locked,
  networkLocked,
  onChange,
  onTouch
}: ConnectionFieldsProps) {
  const network = isNetwork(form.engine);
  const defaultPort = defaultPortOf(form.engine);

  const field = (name: FieldName, disabled: boolean) => ({
    disabled,
    error: Boolean(errors[name]),
    onBlur: () => onTouch(name),
    fullWidth: true as const,
    helperText: errors[name]
  });

  return (
    <>
      <FormCard
        title="Conexão"
        icon={<AppIcon name="service" size="lg" />}
        hint="Como esta conexão aparece na lista e no spock.yaml do projeto."
      >
        <InputField
          {...field('id', locked || editing)}
          className={styles.c7}
          label="Nome da conexão"
          value={form.id}
          onChange={(event) => onChange({ id: slugifyId(event.target.value) })}
          slotProps={{ htmlInput: noSpell }}
        />
        {/* O kit aplica o className ao campo de dentro: quem ocupa a coluna da grade é o envoltório. */}
        <div className={styles.c5}>
          <SelectInput
            label="Tipo de banco"
            fullWidth
            value={form.engine}
            disabled={locked}
            onChange={(event) => onChange({ engine: String(event.target.value) })}
            options={ENGINES.map((item) => ({ label: item.label, value: item.value }))}
          />
        </div>
      </FormCard>

      {network ? (
        <>
          <FormCard
            title="Servidor"
            icon={<AppIcon name="infrastructure" size="lg" />}
            hint={`Só o nome ou o IP, sem porta. Porta vazia usa a padrão do ${engineLabel(form.engine)}${defaultPort ? ` (${defaultPort})` : ''}.`}
          >
            <InputField
              {...field('host', networkLocked)}
              className={styles.c8}
              label="Endereço (host)"
              value={form.host}
              // Colar `servidor:1433` separa na hora; digitar o mesmo só separa ao sair do campo, senão a porta cairia no endereço.
              onChange={(event) => {
                const typed = event.target.value;
                const pasted = typed.length - form.host.length > 1 ? splitHostPort(typed) : null;
                onChange(pasted && form.port.trim() === '' ? pasted : { host: typed.replace(/\s/g, '') });
              }}
              onBlur={() => {
                const split = splitHostPort(form.host);
                if (split && form.port.trim() === '') onChange(split);
                onTouch('host');
              }}
              slotProps={{ htmlInput: noSpell }}
            />
            <InputField
              {...field('port', networkLocked)}
              className={styles.c4}
              label="Porta"
              value={form.port}
              onChange={(event) => onChange({ port: event.target.value.replace(/\D/g, '') })}
              slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 5 } }}
            />
            <InputField
              {...field('database', networkLocked)}
              className={styles.c12}
              label="Banco de dados"
              value={form.database}
              onChange={(event) => onChange({ database: event.target.value })}
              slotProps={{ htmlInput: noSpell }}
            />
          </FormCard>

          <FormCard
            title="Acesso"
            icon={<AppIcon name="credential" size="lg" />}
            hint={
              editing
                ? 'Digite a senha de novo: ela nunca volta para esta tela. Prefira um usuário só de leitura.'
                : 'A senha vai direto para o cofre do sistema, nunca para o projeto nem o Git. Prefira um usuário só de leitura.'
            }
          >
            <InputField
              {...field('user', networkLocked)}
              className={styles.c6}
              label="Usuário"
              value={form.user}
              onChange={(event) => onChange({ user: event.target.value })}
              slotProps={{ htmlInput: { ...noSpell, autoComplete: 'off' } }}
            />
            <InputField
              {...field('password', networkLocked)}
              className={styles.c6}
              label="Senha"
              type="password"
              autoComplete="off"
              value={form.password}
              onChange={(event) => onChange({ password: event.target.value })}
              slotProps={{ htmlInput: noSpell }}
            />
          </FormCard>
        </>
      ) : (
        <FormCard
          title="Arquivo"
          icon={<AppIcon name="file" size="lg" />}
          hint="Caminho dentro do projeto. O SQLite não tem senha. Se o arquivo ainda não existir, o Spock salva e deixa o banco de fora da IDE até ele existir."
        >
          <InputField
            {...field('path', locked)}
            className={styles.c12}
            label="Arquivo do banco (SQLite)"
            value={form.path}
            onChange={(event) => onChange({ path: event.target.value })}
            slotProps={{ htmlInput: { ...noSpell, placeholder: 'db/dev.sqlite' } }}
          />
        </FormCard>
      )}

      <FormCard
        title="Segurança e limites"
        icon={<AppIcon name="safe" size="lg" />}
        hint={`A IDE só faz consultas de leitura. Limite vazio usa ${DEFAULT_MAX_ROWS} linhas; o máximo é ${MAX_ROWS_CEILING}.`}
      >
        {network ? (
          <div className={`${styles.c7} ${styles.check}`}>
            <Checkbox
              label="Exigir conexão segura (SSL)"
              checked={form.ssl}
              disabled={networkLocked}
              onChange={(_, checked) => onChange({ ssl: checked })}
            />
          </div>
        ) : null}
        <InputField
          {...field('maxRows', locked)}
          className={network ? styles.c5 : styles.c12}
          label="Limite de linhas"
          value={form.maxRows}
          onChange={(event) => onChange({ maxRows: event.target.value.replace(/\D/g, '') })}
          slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 4 } }}
        />
      </FormCard>
    </>
  );
}
