import { pathTo } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

export const HOME: NavArea = {
  id: 'home',
  label: 'Home',
  icon: <AppIcon name="home" />,
  to: pathTo('home'),
  description: 'O que fazer agora e o estado da inteligência.',
  keywords: 'início home começar',
  items: []
};
