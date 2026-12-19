import { pathTo, paths } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

/** Preferências do aplicativo. Modelos de IA ficam só em Inteligência: uma entrada, um lugar. */
export const SETTINGS: NavArea = {
  id: 'settings',
  label: 'Configurações',
  icon: <AppIcon name="settings" />,
  to: pathTo('settingsGeneral'),
  description: 'Preferências do aplicativo neste computador.',
  alsoOwns: [paths.settings, paths.settingsAi],
  items: [
    {
      id: 'settings-general',
      group: 'Aplicativo',
      label: 'Geral',
      summary: 'Como o app se comporta',
      keywords: 'iniciar abrir último projeto comportamento tema',
      icon: <AppIcon name="settings" />,
      description: 'Como o Spock Studio se comporta ao abrir neste computador.',
      to: pathTo('settingsGeneral')
    },
    {
      id: 'settings-language',
      group: 'Aplicativo',
      label: 'Idioma',
      summary: 'Interface e agentes',
      icon: <AppIcon name="language" />,
      description: 'Idioma da interface e preferência separada para respostas dos agentes.',
      to: pathTo('settingsLanguage')
    },
    {
      id: 'settings-notifications',
      group: 'Aplicativo',
      label: 'Notificações',
      summary: 'Avisos do sistema operacional',
      icon: <AppIcon name="notification" />,
      description: 'Aprovação pendente, falha de rotina e sincronização.',
      to: pathTo('settingsNotifications')
    },
    {
      id: 'settings-updates',
      group: 'Aplicativo',
      label: 'Atualizações',
      summary: 'Versão e canal de release',
      icon: <AppIcon name="update" />,
      description: 'Versão instalada e checagem manual de novas releases.',
      to: pathTo('settingsUpdates')
    },
    {
      id: 'settings-diagnostics',
      group: 'Suporte',
      label: 'Diagnóstico',
      summary: 'O estado do app e o registro',
      icon: <AppIcon name="diagnostics" />,
      description: 'O estado do motor e o registro para suporte.',
      to: pathTo('settingsDiagnostics')
    },
    {
      id: 'settings-about',
      group: 'Suporte',
      label: 'Sobre',
      summary: 'Versão e licenças',
      icon: <AppIcon name="about" />,
      description: 'Versão, licenças e o que o nome quer dizer.',
      to: pathTo('settingsAbout')
    }
  ]
};
