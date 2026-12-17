import { InputField, type InputFieldProps } from '../../atoms/input-field';
import { AppIcon } from '../../atoms/app-icon';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

type SecretFieldProps = Omit<InputFieldProps, 'type' | 'label'> & {
  /** Também compõe o nome do botão de mostrar/ocultar ("Mostrar Chave de API"). */
  label: string;
};

/**
 * Campo de segredo (chave de API, token): oculto por padrão, com um botão para conferir o que foi colado. O valor nunca
 * sai daqui: quem usa o campo é quem guarda o estado.
 */
export function SecretField({ label, slotProps, ...rest }: SecretFieldProps) {
  const [shown, setShown] = useState(false);

  return (
    <InputField
      {...rest}
      label={label}
      type={shown ? 'text' : 'password'}
      autoComplete="off"
      slotProps={{
        ...slotProps,
        htmlInput: { spellCheck: false, ...slotProps?.htmlInput },
        input: {
          ...slotProps?.input,
          endAdornment: (
            <Button
              type="button"
              variant="text"
              size="small"
              color="inherit"
              disabled={rest.disabled}
              aria-pressed={shown}
              aria-label={`${shown ? 'Ocultar' : 'Mostrar'} ${label}`}
              title={shown ? 'Ocultar' : 'Mostrar'}
              onClick={() => setShown((current) => !current)}
            >
              {shown ? <AppIcon name="hide" size="lg" /> : <AppIcon name="show" size="lg" />}
            </Button>
          )
        }
      }}
    />
  );
}
