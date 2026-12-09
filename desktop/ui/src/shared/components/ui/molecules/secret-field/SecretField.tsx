import { Button, EyeDisableIcon, EyeShowIcon, TextField, type TextFieldProps } from '@mariliz/ui-kit';
import { useState } from 'react';

type SecretFieldProps = Omit<TextFieldProps, 'type' | 'label'> & {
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
    <TextField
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
              {shown ? <EyeDisableIcon fontSize="small" /> : <EyeShowIcon fontSize="small" />}
            </Button>
          )
        }
      }}
    />
  );
}
