import { cn } from '@/shared/utils';

import styles from './AppIcon.module.scss';
import { appIcons, type AppIconName } from './icons';

/** `inherit` acompanha o texto em volta (1em) e cede a quem dimensiona o ícone por fora, como um selo ou um cartão. */
export type AppIconSize = 'inherit' | 'xs' | 'sm' | 'md' | 'lg' | 'xl';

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
