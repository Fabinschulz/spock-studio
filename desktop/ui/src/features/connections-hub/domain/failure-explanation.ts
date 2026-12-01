import { agoText, KIND_LABEL, type HubEntry } from './hub-entry';

/** O que houve e o que fazer, em duas frases; o texto técnico (código e mensagem do motor) fica à parte, para o suporte. */
export interface FailureExplanation {
  happened: string;
  todo: string;
}

const RECONNECT_SERVICE =
  'Crie outra credencial no site da ferramenta e use "Atualizar credencial" em Conexões › Serviços.';
const RETRY_LATER = 'Tente de novo em instantes. Se continuar, o problema está no serviço, não na sua credencial.';
const CHECK_NETWORK = 'Confira a conexão com a internet, ou o proxy da empresa, e tente de novo.';

const KNOWN: Record<string, { happened: string; todo: string | null }> = {
  INTEGRATION_AUTH_FAILED: { happened: 'A ferramenta recusou a credencial.', todo: RECONNECT_SERVICE },
  INTEGRATION_SECRET_REJECTED: { happened: 'A ferramenta não aceitou esta credencial.', todo: RECONNECT_SERVICE },
  INTEGRATION_FORBIDDEN: {
    happened: 'A credencial vale, mas não tem permissão para ler este recurso.',
    todo: 'Dê à credencial acesso de leitura ao recurso no site da ferramenta, ou use outra com esse acesso.'
  },
  INTEGRATION_RESOURCE_NOT_FOUND: {
    happened: 'O recurso não foi encontrado: foi apagado, renomeado ou a credencial não o enxerga.',
    todo: 'Confira o nome do recurso no vínculo do projeto e se a credencial tem acesso a ele.'
  },
  INTEGRATION_UNAVAILABLE: { happened: 'A ferramenta não respondeu.', todo: CHECK_NETWORK },
  INTEGRATION_RATE_LIMITED: {
    happened: 'A ferramenta pediu uma pausa: o limite de requisições foi atingido.',
    todo: 'Espere alguns minutos antes de conferir de novo.'
  },
  CONNECTION_DISCONNECTED: {
    happened: 'A conexão está sem credencial: ela foi apagada deste computador.',
    todo: 'Use "Atualizar credencial" em Conexões › Serviços para conectar de novo.'
  },
  // Sem `todo`: a mensagem do motor já traz o comando certo para aquele provedor (como `aws sso login`), mais útil que um texto geral.
  CLOUD_NOT_AUTHENTICATED: { happened: 'Este computador não está autenticado na conta de nuvem.', todo: null },
  CLOUD_CREDENTIALS_EXPIRED: { happened: 'As credenciais da nuvem expiraram.', todo: null },
  CLOUD_IDENTITY_INVALID: {
    happened: 'A nuvem não reconheceu a identidade configurada.',
    todo: 'Confira o perfil, a conta ou o tenant da conexão em Conexões › Nuvem.'
  },
  CLOUD_PERMISSION_DENIED: {
    happened: 'A identidade entrou, mas não tem permissão para esta leitura.',
    todo: 'Peça à pessoa que administra a conta que libere a leitura. A verificação em Nuvem mostra quais faltam.'
  },
  CLOUD_REGION_INVALID: {
    happened: 'A região configurada não existe ou não está habilitada.',
    todo: 'Corrija a região na conexão, em Conexões › Nuvem.'
  },
  CLOUD_UNAVAILABLE: { happened: 'A nuvem não respondeu.', todo: CHECK_NETWORK },
  CLOUD_SERVICE_DISABLED: {
    happened: 'O serviço de nuvem necessário está desativado na conta.',
    todo: 'Ative o serviço no console do provedor ou peça a quem administra a conta.'
  },
  MODEL_AUTH_FAILED: {
    happened: 'O provedor recusou a chave de API.',
    todo: 'Confira se copiou a chave inteira, sem espaços. Se ela foi apagada ou venceu, crie outra no site do provedor.'
  },
  MODEL_KEY_REJECTED: {
    happened: 'A chave não tem o formato que o provedor usa.',
    todo: 'Copie a chave inteira, sem espaços, no site do provedor.'
  },
  MODEL_ENDPOINT_DENIED: {
    happened: 'O endereço configurado para o provedor não é permitido.',
    todo: 'Use o endereço oficial do provedor, ou o de um gateway autorizado pela sua organização.'
  },
  MODEL_UNAVAILABLE: { happened: 'O provedor de IA não respondeu.', todo: CHECK_NETWORK },
  MODEL_OVERLOADED: { happened: 'O provedor de IA está sobrecarregado.', todo: RETRY_LATER },
  MODEL_RATE_LIMITED: {
    happened: 'O provedor de IA pediu uma pausa: o limite da sua chave foi atingido.',
    todo: 'Espere alguns minutos, ou confira o limite da chave no site do provedor.'
  },
  MODEL_TIMEOUT: { happened: 'O provedor de IA demorou demais para responder.', todo: RETRY_LATER },
  MODEL_KEY_STORE_FAILED: {
    happened: 'Não foi possível guardar a chave neste computador.',
    todo: 'Tente de novo. Se continuar, veja o Diagnóstico e copie as informações para o suporte.'
  }
};

const GENERIC_TODO = 'Confira a conexão e tente de novo. Se continuar, copie o relatório e envie ao suporte.';

/** Um código que a tela não conhece mostra a mensagem do próprio motor, em vez de uma explicação inventada. */
export function explainFailure(code: string, message: string): FailureExplanation {
  const known = KNOWN[code];
  if (!known) return { happened: message, todo: GENERIC_TODO };
  return { happened: known.happened, todo: known.todo ?? message };
}

/**
 * O texto para o suporte. Só traz o que a tela já mostra: nome, tipo, estado e o erro do motor. Credencial nunca chega
 * até aqui, e o relatório não cita caminho de projeto nem conteúdo do que a pessoa faz.
 */
export function formatEntryReport(entry: HubEntry, now: Date): string {
  const lines = [
    `Conexão: ${entry.name}`,
    `Tipo: ${KIND_LABEL[entry.kind]}`,
    `Estado: ${entry.statusLabel}`,
    `Última conferência: ${entry.checkedAt ? `${agoText(entry.checkedAt, now)} (${entry.checkedAt})` : 'nunca'}`
  ];
  if (entry.failure) {
    const explanation = explainFailure(entry.failure.code, entry.failure.message);
    lines.push(
      '',
      `O que aconteceu: ${explanation.happened}`,
      `O que fazer: ${explanation.todo}`,
      '',
      `Código do erro: ${entry.failure.code}`,
      `Mensagem do motor: ${entry.failure.message}`,
      `Quando: ${entry.failure.at}`
    );
  }
  return lines.join('\n');
}
