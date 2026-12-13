import { LocaleProvider } from '@/shared/i18n';
import type { ReactNode } from 'react';

import { AppearanceProvider } from './theme/appearance';

export function AppProviders({ children }: { children: ReactNode }) {
  return (
    <AppearanceProvider>
      <LocaleProvider>{children}</LocaleProvider>
    </AppearanceProvider>
  );
}
