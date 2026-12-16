import { cn } from '@/shared/utils';

import styles from './AppIcon.module.scss';
import { appIcons, type AppIconName } from './icons';

export type AppIconSize = 'sm' | 'md' | 'lg' | 'xl';

interface AppIconProps {
  name: AppIconName;
  size?: AppIconSize;
  className?: string;
}

/**
 * Um ícone do catálogo, com o tamanho e o traço dos tokens. É sempre decorativo: o nome de quem o carrega (botão, link) é
 * que diz o que ele faz.
 */
export function AppIcon({ name, size = 'md', className }: AppIconProps) {
  const Icon = appIcons[name];
  return <Icon className={cn(styles.icon, styles[size], className)} aria-hidden="true" focusable="false" />;
}
