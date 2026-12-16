import { AppIcon } from '../../atoms/app-icon';
import { cn } from '@/shared/utils';
import { Button, Tooltip } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';
import styles from './ActionCard.module.scss';

interface ActionCardProps {
  title: string;
  description: string;
  icon: ReactNode;
  onClick?: () => void;
  variant?: 'primary' | 'default';
  /** Só o título à vista, para grades de atalhos: a descrição continua no nome acessível por descrição e aparece como dica. */
  compact?: boolean;
  /** Quando definido o cartão fica indisponível, mas continua focável (aria-disabled) para o leitor de tela anunciar o motivo. */
  unavailableReason?: string;
}

export function ActionCard({
  title,
  description,
  icon,
  onClick,
  variant = 'default',
  compact = false,
  unavailableReason
}: ActionCardProps) {
  const id = useId();
  const descriptionId = `${id}-descricao`;
  const reasonId = `${id}-motivo`;
  const unavailable = unavailableReason !== undefined;

  const card = (
    <Button
      variant="text"
      color="inherit"
      className={cn(
        styles.card,
        compact && styles.compact,
        variant === 'primary' && !unavailable && styles.primary,
        unavailable && styles.unavailable
      )}
      aria-disabled={unavailable || undefined}
      aria-describedby={unavailable ? `${descriptionId} ${reasonId}` : descriptionId}
      onClick={unavailable ? undefined : onClick}
    >
      <span className={styles.icon} aria-hidden="true">
        {icon}
      </span>
      <span className={styles.body}>
        <span className={styles.heading}>
          <span className={styles.title}>{title}</span>
          {unavailable ? (
            <span id={reasonId} className={styles.badge}>
              {unavailableReason}
              <span className="visually-hidden">: esta atividade ainda não está disponível.</span>
            </span>
          ) : null}
        </span>
        {/* No modo compacto o nome é só o título; a descrição chega como descrição (aria-describedby), que lê mesmo oculta. */}
        <span id={descriptionId} className={styles.description} aria-hidden={compact || undefined}>
          {description}
        </span>
      </span>
      {unavailable ? null : (
        <span className={styles.arrow} aria-hidden="true">
          <AppIcon name="forward" size="lg" />
        </span>
      )}
    </Button>
  );

  return compact ? <Tooltip title={description}>{card}</Tooltip> : card;
}
