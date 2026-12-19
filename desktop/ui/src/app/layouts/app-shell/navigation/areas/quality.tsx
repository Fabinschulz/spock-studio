import { pathTo } from '@/shared/routing';
import { AppIcon } from '@/shared/components';

import type { NavArea } from '../types';

/**
 * Verificar que o sistema faz o que deveria e decidir o que espera a pessoa: a fila de aprovações, o que mudou no
 * código, o sistema rodando em ambiente autorizado e os riscos de segurança.
 */
export const QUALITY: NavArea = {
  id: 'quality',
  label: 'Qualidade',
  icon: <AppIcon name="quality" />,
  to: pathTo('qualityAssessments'),
  description: 'Decida o que espera você, revise o código, avalie o sistema em execução e procure riscos.',
  profiles: ['quality', 'engineering'],
  needsProjectNotice: 'Abra um projeto para liberar as telas de qualidade.',
  projectScoped: true,
  items: [
    {
      id: 'review',
      profiles: ['engineering', 'quality'],
      label: 'Para revisar',
      keywords: 'aprovar aprovação pendências decisões esperando fila histórico atividade trabalho operações',
      summary: 'O que espera a sua decisão',
      icon: <AppIcon name="approvals" />,
      iconTone: 'warning',
      description: 'Execuções, passos do plano de modernização e planos de infraestrutura que esperam a sua decisão.',
      to: pathTo('review')
    },
    {
      id: 'quality',
      label: 'Revisão de código',
      needsProject: true,
      summary: 'Revisa o que mudou no código',
      keywords: 'code review alterações diff commit branch qualidade juízes',
      icon: <AppIcon name="review" />,
      iconTone: 'success',
      description: 'Revisa o que mudou no git, só leitura, com evidências e o que não pôde ser verificado.',
      to: pathTo('quality'),
      end: true
    },
    {
      id: 'assessments',
      profiles: ['quality'],
      label: 'Avaliações do sistema',
      needsProject: true,
      summary: 'Leia e teste o sistema rodando',
      keywords: 'testes e2e navegador ambiente homologação rotas telas endpoints mapa plano cenários credenciais',
      icon: <AppIcon name="assessment" />,
      iconTone: 'info',
      description:
        'O ambiente de teste, o mapa do que o sistema tem e, depois, o plano de testes que você aprova antes de qualquer execução.',
      to: pathTo('qualityAssessments'),
      layout: 'workspace'
    },
    {
      id: 'security',
      profiles: ['engineering'],
      label: 'Segurança',
      needsProject: true,
      summary: 'Procura segredos e riscos',
      keywords: 'engenharia',
      icon: <AppIcon name="security" />,
      iconTone: 'danger',
      description: 'Procura segredos e riscos no projeto e propõe a correção.',
      to: pathTo('security')
    }
  ]
};
