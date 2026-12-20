import { AppIcon } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';

interface CopyButtonProps {
  /** O que o botão copia, pronto para colar; é calculado por quem o usa. */
  text: string;
  label: string;
  /** Nome acessível mais específico quando há vários botões iguais na tela ("Copiar pergunta 2"). */
  accessibleName?: string;
  variant?: 'contained' | 'outlined' | 'text';
  /** A frase que o leitor de tela ouve quando a cópia termina. */
  doneMessage: string;
}

/**
 * Copia o texto para a área de transferência e confirma de três jeitos: o rótulo vira "Copiado", o ícone muda e uma região `status` anuncia. Se a área de
 * transferência recusar, o aviso diz isso e o texto continua disponível para a pessoa copiar de outro modo.
 */
export function CopyButton({ text, label, accessibleName, variant = 'outlined', doneMessage }: CopyButtonProps) {
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 4000 });
  return (
    <>
      <Button
        type="button"
        variant={variant}
        aria-label={state === 'copied' ? undefined : accessibleName}
        startIcon={<AppIcon name={state === 'copied' ? 'check' : 'copy'} size="inherit" />}
        onClick={() => void copy(text)}
      >
        {state === 'copied' ? 'Copiado' : label}
      </Button>
      {state === 'idle' ? null : (
        <span role="status" className="visually-hidden">
          {state === 'copied' ? doneMessage : 'Não foi possível copiar. Tente de novo ou selecione o texto à mão.'}
        </span>
      )}
    </>
  );
}
