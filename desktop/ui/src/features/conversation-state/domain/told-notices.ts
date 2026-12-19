/**
 * O que o Spock já disse nesta conversa. O motor monta o resultado de cada pedido do zero e repete os mesmos avisos de ambiente
 * ("sem modelo", "sem Harness", "nenhum serviço vinculado") a cada turno; a tela lembra o que já mostrou para não repetir enquanto o
 * texto for o mesmo. Fica só em memória: depois de reabrir o aplicativo o aviso volta uma vez, que é quando a pessoa precisa dele.
 */
export interface ToldNotices {
  /** Em qual pedido (`by`) esta linha foi dita pela primeira vez nesta conversa; `undefined` se ainda não foi. */
  toldBy: (sessionId: string, line: string) => string | undefined;
  /** Registra o que o pedido `by` acabou de dizer; o que já estava registrado continua com o pedido que o disse primeiro. */
  tell: (sessionId: string, lines: readonly string[], by: string) => void;
  /** O ambiente mudou (modelo, Harness, serviços): o que valia antes não vale mais, e o aviso pode voltar. */
  forgetAll: () => void;
}

export function createToldNotices(): ToldNotices {
  const bySession = new Map<string, Map<string, string>>();
  return {
    toldBy: (sessionId, line) => bySession.get(sessionId)?.get(line),
    tell: (sessionId, lines, by) => {
      let told = bySession.get(sessionId);
      if (!told) {
        told = new Map();
        bySession.set(sessionId, told);
      }
      for (const line of lines) if (!told.has(line)) told.set(line, by);
    },
    forgetAll: () => bySession.clear()
  };
}

/**
 * Das linhas deste pedido, as que um pedido anterior da mesma conversa já disse. O próprio pedido nunca se repete: ao reabrir o
 * mesmo resultado, ele continua inteiro.
 */
export function repeatedLines(
  told: ToldNotices,
  sessionId: string,
  by: string,
  lines: readonly string[]
): ReadonlySet<string> {
  const repeated = new Set<string>();
  for (const line of lines) {
    const first = told.toldBy(sessionId, line);
    if (first !== undefined && first !== by) repeated.add(line);
  }
  return repeated;
}
