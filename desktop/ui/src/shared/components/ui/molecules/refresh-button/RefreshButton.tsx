import { AppIcon } from '../../atoms/app-icon';
import { Button, type ButtonProps } from '@mariliz/ui-kit';

export interface RefreshButtonProps extends Omit<ButtonProps, 'children' | 'startIcon' | 'variant' | 'size'> {
  /** O que o botão diz: "Atualizar" por padrão, "Ler de novo" onde o que se refaz é uma leitura. */
  label?: string;
  /** Enquanto a leitura roda, o botão fica parado e troca o texto por `busyLabel`. */
  busy?: boolean;
  busyLabel?: string;
}

/**
 * A ação de refazer a leitura de uma tela, sempre igual: ícone de atualizar e rótulo, discreta e pequena. Tela nenhuma
 * deve ter só o ícone ou só o texto, para a pessoa reconhecer a ação no mesmo lugar em todo o app.
 */
export function RefreshButton({
  label = 'Atualizar',
  busy = false,
  busyLabel,
  disabled,
  color = 'inherit',
  ...rest
}: RefreshButtonProps) {
  return (
    <Button
      type="button"
      variant="outlined"
      size="small"
      color={color}
      startIcon={<AppIcon name="refresh" size="sm" />}
      disabled={disabled || busy}
      {...rest}
    >
      {busy && busyLabel ? busyLabel : label}
    </Button>
  );
}
