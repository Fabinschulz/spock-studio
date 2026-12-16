import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';

import { AppIcon } from '../app-icon';
import styles from './ProviderLogo.module.scss';
import { hasProviderLogo, PROVIDER_LOGOS } from './provider-logos';

export interface ProviderLogoProps {
  /** O id do provedor como o motor o chama ("github", "azure", "openai"). */
  provider: string;
  /** Para quando não há marca oficial no conjunto (ex.: um gateway compatível com OpenAI). */
  fallback?: ReactNode;
  size?: 'sm' | 'md';
  className?: string;
}

/**
 * A marca do provedor numa área de tamanho fixo, para a lista inteira alinhar. É decorativa: o nome do serviço sempre
 * vem escrito ao lado, e é ele que o leitor de tela lê.
 */
export function ProviderLogo({ provider, fallback, size = 'md', className }: ProviderLogoProps) {
  const logo = hasProviderLogo(provider) ? PROVIDER_LOGOS[provider] : null;
  const color = logo && 'color' in logo ? logo.color : undefined;

  return (
    <span className={cn(styles.tile, styles[size], className)} aria-hidden="true">
      {logo ? (
        <svg className={styles.mark} viewBox="0 0 24 24" focusable="false">
          <path d={logo.path} fill={color ?? 'currentColor'} />
        </svg>
      ) : (
        (fallback ?? <AppIcon name="service" size={size === 'sm' ? 'xs' : 'md'} />)
      )}
    </span>
  );
}
