# Retenção e rotação da auditoria

A trilha é o arquivo `audit.ndjson` na pasta de dados do Spock: uma linha JSON por operação (`at`, `action`, `detail`), gravada pelo
aplicativo e pelo servidor MCP de cada IDE (um processo `spock mcp` por sessão), todos no mesmo arquivo. Este texto diz quanto dela
fica, como ela gira e o que pode entrar nela. O código é `FileAuditLog` e `AuditRetention`.

## Política

- **Gira por tamanho.** Passando de **8 MB**, o arquivo ativo vira `audit.<primeira linha>.ndjson` e um `audit.ndjson` novo começa.
- **Guarda os 10 rodados mais novos** (cerca de 80 MB no máximo, mais o ativo). O mais antigo sai primeiro; o mais novo nunca sai,
  porque é dele que a numeração das linhas continua.
- **Ajuste** só para cima ou para baixo, nunca para desligar: `MARILIZ_AUDIT_MAX_MB` (inteiro de 1 a 1.000.000) e
  `MARILIZ_AUDIT_KEEP_FILES` (inteiro de 1 em diante). Valor ausente ou inválido fica no padrão.
- **Não há poda por idade.** A trilha é evidência; o tamanho já limita o que fica, e o que sai, sai do lado mais antigo.

## Como gira sem perder linha

- **A linha citada não muda de lugar.** `auditLine` e o id `audit:<linha>` do `audit.read` contam as linhas do conjunto de arquivos,
  não só do ativo. O nome do rodado leva o número da primeira linha dele, então apagar rodados antigos não renumera os que ficam.
- **Escrita primeiro, giro depois.** A linha é gravada e só então se vê o tamanho. Girar é um favor: se outro processo está com o
  arquivo aberto (o Windows não deixa renomear) ou está girando agora, fica para a próxima gravação.
- **Um giro por vez.** Quem gira toma uma trava de arquivo (`audit.rotate.lock`) e confere o tamanho de novo antes de renomear. A
  escrita comum não toma a trava, então processos `spock mcp` diferentes não esperam uns pelos outros.
- **A leitura atravessa os arquivos.** `ReadAll` lê do mais novo para o mais antigo, até as últimas 100.000 linhas, sem pedir
  exclusividade (quem lê não segura quem grava nem quem gira). Se o conjunto de arquivos mudou no meio da leitura, lê de novo.
  Linha ilegível em qualquer arquivo é pulada sem mudar a numeração das outras.
- **Limite conhecido.** Em Linux e macOS, o renome vale mesmo com o arquivo aberto por outro processo; uma linha gravada na janela
  de microssegundos entre abrir e renomear cai no rodado e desloca em um a numeração das linhas seguintes. Não perde linha.

## O que pode entrar na trilha

A regra daqui em diante, conferida por teste onde dá (hoje, o carimbo da conexão; os registros que já existem não foram varridos):

- `detail` leva **identificadores e contagens**, nunca texto de pedido, código, trecho de arquivo, segredo ou valor de credencial.
- **Nenhum caminho absoluto** da máquina da pessoa. Caminho de projeto entra relativo ao projeto, quando entra.
- O servidor MCP carimba só `connectionId` (`cx-` mais 12 hexadecimais), `origin` (`mcp`) e `client` (o nome que a IDE deu de si), sem
  sobrescrever o que a linha já traz. Campo novo na trilha (por exemplo o `traceId` do INT-10) segue a mesma regra: identificador curto.
- Quem precisar guardar mais do que isso guarda no registro próprio do assunto (Boot, entregas de contexto, revisões), que têm a
  retenção deles, e põe na trilha só o identificador que liga os dois.
