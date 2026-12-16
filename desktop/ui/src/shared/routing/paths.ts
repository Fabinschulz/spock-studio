export const paths = {
  home: '/',
  /** A primeira abertura: perfil, projeto, conexões, modelo e resumo. Volta pelas Configurações › Geral. */
  onboarding: '/boas-vindas',
  project: '/projeto',
  projectHarness: '/projeto/harness',
  projectKnowledge: '/projeto/conhecimento',
  projectArchitecture: '/projeto/arquitetura',
  projectCatalog: '/projeto/catalogo',
  projectDatabase: '/projeto/banco',
  configure: '/configurar',
  engineeringRequest: '/pedido',
  agents: '/agentes',
  /** Ligar o Spock na IDE/CLI (MCP); aba irmã de Pedir em Agentes de IA. */
  agentsIde: '/agentes/ide',
  security: '/seguranca',
  quality: '/qualidade',
  /** As avaliações do sistema em execução; a Revisão de código continua em `/qualidade`, com o endereço de sempre. */
  qualityAssessments: '/qualidade/avaliacoes',
  idea: '/ideia',
  portfolio: '/portfolio',
  management: '/gestao',
  assistant: '/gestao/assistente',
  report: '/gestao/relatorio',
  runs: '/execucoes',
  /** A visão geral das tarefas do ciclo; cada tarefa abre em `cyclePattern`. */
  cycle: '/ciclo',
  routines: '/rotinas',
  review: '/para-revisar',
  usage: '/uso-de-modelos',
  timeline: '/linha-do-tempo',
  audit: '/auditoria',
  connections: '/conexoes',
  integrations: '/integracoes',
  cloud: '/cloud',
  infrastructure: '/infraestrutura',
  // Modelos de IA ficam só em Conexões. `/configuracoes/ia` redireciona para cá (atalhos e links antigos).
  connectionsModels: '/conexoes/modelos',
  settings: '/configuracoes',
  settingsAi: '/configuracoes/ia',
  settingsGeneral: '/configuracoes/geral',
  settingsDiagnostics: '/configuracoes/diagnostico',
  settingsNotifications: '/configuracoes/notificacoes',
  settingsLanguage: '/configuracoes/idioma',
  settingsUpdates: '/configuracoes/atualizacoes',
  settingsAbout: '/configuracoes/sobre'
} as const;

export const executionPattern = '/execucao/:runId';
export const cyclePattern = '/ciclo/:key';

export type RouteName = keyof typeof paths;

export function pathTo(name: RouteName): string {
  return paths[name];
}

/** O prefixo vale também para tudo abaixo dele: `/gestao` cobre `/gestao/assistente`. */
export function isWithin(pathname: string, prefix: string): boolean {
  return pathname === prefix || pathname.startsWith(`${prefix}/`);
}

export function executionPath(runId: string): string {
  return executionPattern.replace(':runId', encodeURIComponent(runId));
}

export function cyclePath(key: string): string {
  return cyclePattern.replace(':key', encodeURIComponent(key));
}
