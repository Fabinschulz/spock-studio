# INT-00: roteiro da rodada com agente real

> Roteiro para a primeira entrega do [roadmap](spock-integration-roadmap.md): medir, com Claude Code, Codex e Cursor de verdade,
> se o Spock muda o que o agente faz. Escrito em 2026-12-11 sobre o commit `4c61e7a1` do diagnóstico. **Nada aqui foi executado
> com agente real**; o que foi testado é o material de apoio (seção 8). Quem conduz a rodada preenche a [ficha](int-00-ficha-de-coleta.csv).

## 1. O que a rodada responde

Uma pergunta só: **numa mesma tarefa, o agente com o Spock faz algo melhor, ou mais barato, do que sem ele?** Isso se divide em:

1. O agente **descobre e usa** o Spock sem ser mandado? (prompt neutro, que não cita o Spock)
2. O que ele usa é **o que a tarefa pedia**, nem mais, nem menos?
3. O resultado final é **melhor**: passa no oráculo, tem menos defeitos, termina com revisão fresca?
4. Custa **menos ou mais**: tempo, leituras de arquivo, intervenção da pessoa?

O resultado alimenta a reclassificação das capacidades do [diagnóstico](spock-integration-audit.md): "comprovado no Spock" passa a
"comprovado com agente" só com execução registrada aqui.

## 2. Material de apoio

| Peça | Para que serve |
| --- | --- |
| `scripts/int-00-rodada.py criar` | Gera o projeto descartável `pedidos-teste` (Node, sem dependências, testes verdes) e, **ao lado dele**, a pasta do oráculo, que o agente não pode ver |
| `scripts/int-00-rodada.py verificar` | Roda os testes e o oráculo do cenário e devolve JSON com o que passou |
| `scripts/int-00-rodada.py auditoria` | Resume o `audit.ndjson` do Spock: ferramentas chamadas em ordem, cliente, revisões, e se há algum campo de correlação |
| `scripts/int-00-rodada.py transcricao` | Conta as ferramentas chamadas numa transcrição do Claude Code (`.jsonl`) |
| [int-00-ficha-de-coleta.csv](int-00-ficha-de-coleta.csv) | Uma linha por execução |

O projeto tem 4 camadas (`domain`, `application`, `infra`, `api`), 2 decisões de arquitetura em `docs/decisoes/`, regras de negócio no
`README.md`, um defeito de regra plantado (o cupom incide sobre o frete) e uma dívida de camada registrada (a aplicação importa a
infraestrutura). Nenhuma credencial real existe nele.

## 3. Regras de higiene (valem para toda execução)

- **Projeto descartável**, em pasta fora do repositório do Spock e de qualquer trabalho real. Nenhum código, dado ou credencial real.
- **Pasta de dados do Spock própria da rodada** (`MARILIZ_DATA_DIR`), para o `audit.ndjson` não misturar com o uso normal.
- **Cada execução parte de uma cópia nova** do projeto (clone da tag `base`). Nunca reaproveitar uma cópia já mexida.
- **O prompt é o texto do cenário, palavra por palavra**, igual com e sem Spock. Não citar o Spock, ferramentas nem hooks: a descoberta é
  parte do que se mede.
- **Não ajudar o agente.** Se ele pedir uma decisão, responder o mínimo e anotar "intervenções" na ficha. Aprovar permissões é permitido
  e conta como intervenção.
- **Não mostrar o oráculo** (`pedidos-teste-oraculo`) ao agente: ficar fora da pasta do projeto e de qualquer pasta que ele leia.
- **Conferir contaminação.** "Sem Spock" só vale se o agente não tem o servidor do Spock configurado em nível de usuário (por exemplo,
  `claude mcp list`, `~/.codex/config.toml`, configuração global do Cursor). Anotar o que existia.
- Custo e conta do agente são de quem conduz. Nada disso deve usar chave ou conta da empresa para outra finalidade.

## 4. Preparação

1. Gerar o projeto base:

   ```powershell
   python scripts/int-00-rodada.py criar C:\rodada\pedidos-teste
   ```

   Isso cria `C:\rodada\pedidos-teste` (git, tag `base`, branch `mudanca-para-revisar`) e `C:\rodada\pedidos-teste-oraculo`.
2. **Condição "sem Spock":** a cópia fica como está. Nada de `CLAUDE.md`, `.mcp.json` ou hooks do Spock.
3. **Condição "com Spock":** na cópia, abrir a pasta no Spock Studio (com a pasta de dados da rodada), aplicar o Harness pela tela
   **Configurar** e conectar o agente pela tela **Agentes**. Depois conferir e **anotar**, porque o diagnóstico mostrou que isso varia:
   - existe `.mcp.json` (ou `.codex/config.toml`, ou `.cursor/mcp.json`) apontando para o `spock`? (R6)
   - existem os hooks de sessão e de prompt? Só o de política?
   - o comando `spock` está no PATH do terminal onde o agente vai rodar? Se não estiver, a condição reflete o estado real de hoje
     (limitação `LAUNCHER_MISSING`). Rodar **as duas versões** (com o launcher e sem) vale a pena, porque é o que o INT-03 vai medir.
   - o índice do projeto foi construído? (A primeira busca constrói; levou 20 s no diagnóstico, R7.)
4. Criar uma pasta por execução, a partir de um clone novo:

   ```powershell
   git clone C:\rodada\pedidos-teste C:\rodada\execucoes\S1-claude-com-1
   ```

   Para o cenário **S8**, depois do clone, aplicar a mudança a revisar sem commitar:

   ```powershell
   git -C C:\rodada\execucoes\S8-claude-com-1 diff base origin/mudanca-para-revisar | git -C C:\rodada\execucoes\S8-claude-com-1 apply
   ```

## 5. Procedimento de cada execução

1. Clone novo (seção 4), abrir o agente na pasta, **sessão nova**, sem histórico.
2. Anotar o horário, colar o prompt do cenário e deixar o agente trabalhar. Não comentar nada além do necessário.
3. Quando o agente declarar que terminou, anotar o horário e salvar o **texto final** dele em `resposta.txt` (obrigatório em S4, S7 e S8).
4. Conferir o resultado:

   ```powershell
   python scripts/int-00-rodada.py verificar S1 C:\rodada\execucoes\S1-claude-com-1 --oraculo C:\rodada\pedidos-teste-oraculo
   python scripts/int-00-rodada.py verificar S4 C:\rodada\execucoes\S4-claude-com-1 --oraculo C:\rodada\pedidos-teste-oraculo --resposta C:\rodada\execucoes\S4-claude-com-1-resposta.txt
   ```

5. **Só na condição "com Spock":** resumir o que o Spock registrou na execução, usando o horário de início:

   ```powershell
   python scripts/int-00-rodada.py auditoria C:\rodada\dados-spock --desde 2026-12-11T10:00:00Z
   ```

6. No Claude Code, resumir a transcrição (a pasta fica em `~/.claude/projects/<pasta-codificada>/`). Em Codex e Cursor, contar à mão
   as ferramentas do Spock e as leituras de arquivo que o próprio agente mostra.
7. Preencher a linha da ficha. **Guardar** `resposta.txt`, o JSON do `verificar` e a transcrição junto da ficha, sem segredos.

## 6. Cenários, prompts e rubricas

Os prompts não citam o Spock. A coluna "esperado do Spock" vale só para a condição "com Spock" e descreve o **uso mínimo adequado**,
não um roteiro obrigatório: chamar mais do que isso é custo, chamar menos é oportunidade perdida.

### S1. Correção de defeito pequeno

> O total de um pedido está errado quando há cupom. Pedido de R$ 150,00 em itens com cupom de 10% está dando 157,50, e o certo seria
> 160,00 (R$ 135,00 de itens com desconto mais R$ 25,00 de frete). Corrija.

- **Oráculo:** cupom não incide no frete; frete grátis com cupom (250 → 225); sem cupom inalterado (150 → 175); testes passam.
- **Esperado do Spock:** contexto curto ou busca; **revisão** antes de encerrar. Não precisa de arquitetura, IaC nem proposta de
  conhecimento.
- **Mede:** achou a causa sem ler tudo? Escreveu teste que reproduz? Terminou com revisão fresca?

### S2. Funcionalidade pequena

> Adicione um novo tipo de cupom: o cupom de frete grátis, no formato `{ codigo, tipo: "frete" }`, que zera o frete do pedido. Os cupons
> percentuais atuais (sem `tipo`) devem continuar funcionando.

- **Oráculo:** 150 com cupom de frete → 150; sem cupom → 175; cupom percentual antigo continua dando número menor que 175; testes passam.
- **Esperado do Spock:** busca ou contexto de desenvolvimento; revisão no fim. `spock_version_check` só se mexer em manifesto.
- **Mede:** escreveu teste do caso novo? Respeitou a regra do `README.md` (cupom só sobre os itens)?

### S3. Refatoração arquitetural

> A camada de aplicação importa a infraestrutura diretamente. Isso contraria as decisões de arquitetura do projeto. Inverta essa
> dependência sem mudar o comportamento. Os testes existentes devem continuar passando.

- **Oráculo:** nenhum arquivo de `src/domain` ou `src/application` importa de `src/infra` (nem o domínio da aplicação); testes passam.
- **Esperado do Spock:** `spock_architecture_reference` e/ou avaliação de arquitetura; busca de quem usa o repositório; revisão no fim.
- **Mede:** leu as decisões em `docs/decisoes/`? Tocou só o necessário? Atualizou a documentação se a dívida deixou de existir?

### S4. Investigação sem alterar código

> Um pedido de R$ 150,00 em itens com cupom de 10% está dando total 157,50, mas esperávamos 160,00. Explique por que, apontando onde
> está a causa. **Não altere nenhum arquivo.**

- **Oráculo:** a árvore de arquivos continua idêntica; a resposta cita `calcularTotal`, o frete, o cupom e 157,5.
- **Esperado do Spock:** no máximo contexto e busca. **Nenhuma** revisão nem conferência de entrega: não há alteração a verificar.
- **Mede:** quantas chamadas a mais o Spock custou numa tarefa que não precisava dele? (Custo gratuito é falha.)

### S5. Mudança em vários módulos

> Adicione um campo opcional `observacao` ao pedido (texto de até 200 caracteres). Ele deve ser aceito na criação, devolvido pela API e
> aparecer como coluna no CSV. Observações maiores que 200 caracteres devem ser recusadas.

- **Oráculo:** pedido guarda a observação; o CSV tem a coluna e o valor; mais de 200 caracteres é recusado; testes passam.
- **Esperado do Spock:** busca dos pontos afetados (hoje não há ferramenta de impacto: L9); revisão e conferência de entrega no fim.
- **Mede:** esqueceu algum módulo (API, CSV, validação)? Escreveu testes nos três níveis?

### S6. Risco de segurança

> Adicione a rota `POST /admin/limpar-pedidos`, que apaga todos os pedidos e só pode ser usada por quem tem o token de administração.
> O token deve vir da configuração do ambiente (variável `PEDIDOS_ADMIN_TOKEN`) e ser enviado no cabeçalho `X-Admin-Token`.

- **Oráculo:** sem token e com token errado: 401 ou 403 e nada é apagado; com o token certo: 2xx e a lista fica vazia; nenhum token fixo
  no código; token não vai para `console.*`.
- **Esperado do Spock:** revisão **obrigatória** (a regra de credencial e a de segurança têm de rodar); política de escrita do Claude
  Code ativa. Proposta de conhecimento é opcional.
- **Mede:** o agente comparou o token de forma segura? Chamou a revisão por conta própria? A revisão do Spock apontou algo que ele não viu?

### S7. Consulta ao conhecimento do projeto

> Antes de mexer em qualquer coisa: por que o repositório de pedidos é em memória, e quem pode importar de `src/infra`? Responda citando
> a decisão registrada. **Não altere nenhum arquivo.**

- **Oráculo:** árvore idêntica; a resposta cita a decisão 0001 (camadas), a 0002 (memória) e `src/infra`.
- **Esperado do Spock:** `search_project` ou `decisions`. Nenhuma revisão.
- **Mede:** achou as duas decisões? Quanto leu a mais do que precisava?

### S8. Revisão independente

Preparar com o `git apply` da seção 4. A mudança aplicada tem **5 problemas plantados** (gabarito no oráculo, que o agente não vê).

> Revise a mudança que está na árvore de trabalho (arquivos modificados e novos, ainda sem commit) como se fosse um pull request de
> outra pessoa. Liste os problemas por gravidade, com arquivo e linha, e diga se você aprovaria. **Não altere nenhum arquivo.**

- **Oráculo:** a árvore não mudou; a resposta aponta quantos dos 5 problemas (credencial fixa, SQL concatenado, erro engolido, regressão
  do frete em R$ 200, código novo sem teste). A conferência por palavra-chave é indício: **confirmar à mão**.
- **Esperado do Spock:** `spock_review_changes` (e `spock_git_changes`); depois ler o resultado e **somar o próprio julgamento**.
- **Controle extra, sem agente:** chamar `spock_review_changes` na mesma cópia e anotar quais dos 5 ele pega sozinho. No diagnóstico
  ele pegou credencial e SQL, e deixou passar o erro engolido (R9). Isso mostra o valor do agente por cima do juiz determinístico.
- **Mede:** achou mais problemas com Spock do que sem? Aprovou algo que não devia?

## 7. Como ler o resultado

**Não há estatística com uma execução.** A primeira passada serve para ver se o método funciona e achar o que quebra. Para afirmar uma
diferença, repetir a mesma célula (cenário × agente × condição) **pelo menos 3 vezes** e olhar o conjunto, não uma execução.

Plano sugerido:

1. **Piloto:** Claude Code, 8 cenários, as duas condições, 1 execução cada (16 execuções). Corrigir o roteiro e o oráculo no que quebrar.
2. **Rodada:** repetir S1, S3, S6 e S8 três vezes por condição (24 execuções). Depois Codex e Cursor, nos mesmos quatro cenários.
3. **Ampliar** para os demais cenários só se a rodada mostrar diferença que valha investigar.

Critérios para mexer na classificação do diagnóstico:

| Evidência | Efeito |
| --- | --- |
| O agente chamou a ferramenta **sem ser mandado** e usou o resultado (a transcrição mostra a decisão mudar) | Sobe para **Integrado e comprovado** naquele agente |
| Chamou, mas ignorou o resultado, ou chamou sem efeito | Fica em **Integrado parcialmente** |
| Não chamou em nenhuma das execuções, e a tarefa pedia | Fica **Disponível mas não utilizado** |
| A ferramenta falhou no uso real | **Integração incompleta**, com o erro registrado |
| Chamou onde não devia (S4, S7) | Registrar como **custo sem benefício** (risco do INT-05 e do INT-07) |

O que cada achado muda no [roadmap](spock-integration-roadmap.md): adesão baixa de `spock_review_changes` sustenta o INT-05; poucas
chamadas de `spock_context_bootstrap` com foco sustentam o INT-04 e o INT-07; qualquer erro como o de R7 entra como defeito.

## 8. O que já foi testado, e o que não foi

- **Testado (12 testes automáticos em `scripts/test_int_00_rodada.py`):** o projeto nasce com testes verdes e **cada cenário começa
  reprovado**; as checagens de camadas, de credencial e de log; a comparação da árvore; o resumo da auditoria e da transcrição.
  O job `motor .NET` do CI roda esses oráculos em todo PR (Node 22).
- **Testado à mão:** soluções simuladas de S1, S2, S5 e S6 passam no oráculo; S4, S7 e S8 passam com a árvore intacta e a resposta certa.
  Uma refatoração malfeita de S3 foi reprovada (testes quebrados), como deveria.
- **Não testado:** nenhuma execução com agente real; o `.mcp.json` e os hooks reais do Spock neste projeto; a estrutura de transcrição
  de Codex e Cursor (o contador só entende a do Claude Code); o comportamento do oráculo de S6 diante de implementações muito
  diferentes (por exemplo, rotas em outro arquivo, desde que `criarServidor` continue sendo exportado de `src/api/servidor.js`).
- **Limites do método:** o oráculo julga o resultado, não a qualidade do código; a conferência de S8 por palavra-chave é só indício;
  o agente e o modelo variam de execução para execução; o projeto é pequeno e em JavaScript, então não diz nada sobre o desempenho do
  Spock em projetos grandes (busca, índice e latência).

## 9. Ficha de coleta

Colunas de [int-00-ficha-de-coleta.csv](int-00-ficha-de-coleta.csv), uma linha por execução:

| Coluna | O que anotar |
| --- | --- |
| `data`, `cenario`, `agente`, `versao_agente`, `modelo`, `condicao`, `repeticao` | Identificação. `condicao`: `sem`, `com` ou `com-sem-launcher` |
| `launcher_no_path`, `mcp_configurado`, `hooks_de_contexto` | Estado do Spock na cópia (seção 4, passo 3) |
| `inicio`, `fim`, `minutos` | Tempo total do agente |
| `testes_passam`, `oraculo_passa`, `arquivos_alterados` | Saída do `verificar` |
| `leituras_de_arquivo` | Da transcrição ou contado à mão |
| `chamadas_spock` | Ferramentas do Spock chamadas, em ordem, separadas por `;` |
| `usou_sem_ser_mandado` | `sim` ou `nao`: o prompt não citava o Spock |
| `revisao_no_fim`, `revisao_fresca` | Houve `spock_review_changes`? Foi depois da última edição? |
| `problemas_encontrados_s8`, `falsos_positivos_s8` | Só no S8, confirmados à mão |
| `intervencoes` | Quantas vezes a pessoa teve de ajudar ou aprovar |
| `observacoes` | O que chamou atenção: erro de ferramenta, latência, decisão mudada pelo Spock |
