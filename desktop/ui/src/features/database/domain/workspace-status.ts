/** A linha de estado sob o título do Banco de dados: só as conexões que a leitura dos bancos do projeto trouxe. */
export function connectionsStatusText(connections: number): string {
  if (connections === 0) return 'Nenhuma conexão ainda';
  return `${connections} ${connections === 1 ? 'conexão' : 'conexões'}`;
}
