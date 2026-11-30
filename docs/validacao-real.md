# Validação real

Quase tudo o que o Spock faz com IA e com integrações foi provado só com dublês: um provedor de modelo roteirizado, um
GitHub e um Jira falsos. Este documento diz o que falta provar com dados reais, como provar e onde registrar o resultado.

## O que ainda não foi provado

| Área | O que os testes de hoje provam | O que só um dado real prova | Teste ao vivo |
| --- | --- | --- | --- |
| Sincronização do GitHub | Paginação, retomada e idempotência com respostas escritas no teste | Limite de chamadas, campos reais, repositório grande | `LiveValidationTests` |
| Sincronização do Jira | O conector inteiro, só com dublês | Campos que variam por site, JQL real, paginação real | `LiveValidationTests` |
| Chave do modelo no cofre e assistente gerencial | O verificador aceita e descarta afirmações roteirizadas | Quanto o verificador descarta de uma resposta real | `LiveValidationTests` |
| Investigação de gestão (LangGraph) | O grafo e o pontuador com respostas de referência | Nota das respostas de um modelo real, por provedor | `ManagementEvalLiveTests` |
| Da ideia ao projeto (fase A) | Checagens e segunda tentativa com respostas roteirizadas | Quantas etapas um modelo real escreve de um jeito que as checagens aceitam, e com quantas tentativas | `IdeaLiveTests` |
| Cofre no Linux e no macOS | A lógica, com um cofre falso | O `secret-tool` e o Keychain de verdade | `UnixVaultRealityTests` (rodar na máquina) |
| Reconhecimento de intenção do Boot por modelo (BD-1) | O encanamento e as garantias, com um modelo dublê que responde por regra: só onde o léxico não resolve, ids conferidos no catálogo, falha igual ao léxico, sem segredo nem texto no registro | Quanto o modelo acerta nas frases que o léxico erra (holdout), quanto ele estraga, quantos tokens gasta por pedido e quanto demora | `BootIntentModelEvalTests` (`Holdout_ao_vivo_com_a_OpenAI`, `Holdout_ao_vivo_com_a_Anthropic`) |

O que falta provar do Universal Boot (modelo real, uma IDE chamando `spock_boot`, o aplicativo com modelo e MCP, um projeto real, a
queda real de processo, Linux e macOS) está em [ROADMAP §7.1](ROADMAP.md), com o que cada item exige e o critério de aceite (BP-02 a BP-07).

Ficam fora daqui, porque pedem uma pessoa na frente da tela: a conferência das telas no Tauri com leitor de tela e com o
zoom e o alto contraste do Windows de verdade. A parte que se mede sem pessoa já foi feita em 2026-11-29, dirigindo o
aplicativo por CDP (árvore de acessibilidade, foco, contraste, zoom e `forced-colors` emulados, 26 telas, sem modelo e sem
chave): está em [acessibilidade/AUDITORIA.md](acessibilidade/AUDITORIA.md), com seis correções. O que o Narrador e o NVDA
anunciam **não foi validado**; o passo a passo e a tabela de resultado em branco estão em
[acessibilidade/ROTEIRO-LEITOR-DE-TELA.md](acessibilidade/ROTEIRO-LEITOR-DE-TELA.md).

## Como rodar

Defina as variáveis no seu terminal, nunca no chat nem em arquivo. Basta definir os grupos que quiser validar; o que
ficar sem variável aparece como ignorado, nunca como aprovado.

```powershell
$env:MARILIZ_LIVE_GITHUB_TOKEN = "..."; $env:MARILIZ_LIVE_GITHUB_REPO = "dono/repositorio"
$env:MARILIZ_LIVE_JIRA_SITE = "https://equipe.atlassian.net"; $env:MARILIZ_LIVE_JIRA_EMAIL = "..."
$env:MARILIZ_LIVE_JIRA_TOKEN = "..."; $env:MARILIZ_LIVE_JIRA_PROJECT = "CHAVE"
$env:MARILIZ_LIVE_OPENAI_KEY = "..."
$env:MARILIZ_LIVE_ANTHROPIC_KEY = "..."
$env:MARILIZ_LIVE_GOOGLE_KEY = "..."
python scripts/live-validation.py
```

O script mostra o que vai rodar e o que fica ignorado, roda os três conjuntos de testes ao vivo, pontua as respostas das
evals de gestão com `intelligence/evaluations/management.py` e grava o relatório numa pasta temporária (ou em `--out`).
Antes de terminar ele confere que nenhum token ou chave foi parar nos arquivos da pasta. O relatório traz só contagens,
estados, tentativas e tokens.

Use credenciais de teste: um repositório e um projeto do Jira sem dado sensível, e chaves com limite de gasto.

`scripts/live-campaign.py` é a campanha completa, em fases (`probe`, `evals`, `idea`, `boot`, `validation`, `workflow`, `iac`): testa a chave
contra o servidor antes de começar, repete só os casos derrubados por falha do provedor, junta rodadas e grava o relatório sem
segredo. As chaves entram só por prompt oculto (`--phases` escolhe as fases, `--gateway` e `--*-model` apontam um gateway
compatível, `--chat-timeout` sobe o prazo do chat). As varreduras do protocolo e do MCP (`ProtocolSweepTests` e `McpToolSweepTests`, em `Mariliz.Runtime.IntegrationTests`) não usam chave nem modelo e rodam com o `dotnet test` comum.

O reconhecimento de intenção do Boot por modelo tem um teste ao vivo próprio, que não passa pelo script acima. Com a chave
definida no terminal (`MARILIZ_LIVE_OPENAI_KEY` ou `MARILIZ_LIVE_ANTHROPIC_KEY`):

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests --filter "FullyQualifiedName~BootIntentModelEvalTests" --logger "console;verbosity=detailed"
```

Ele roda as 14 frases do holdout da eval de intenção (nunca usadas para ajustar os termos) uma vez só pelo léxico e outra com
o modelo nos casos em que o léxico não resolve, e escreve no resultado do teste o acerto das duas medidas, o que o modelo
acertou e o que estragou, o número de chamadas, os tokens de entrada e de saída e o tempo. São no máximo 14 chamadas curtas
(até 120 tokens de saída). A pergunta que ele responde: vale manter o segundo estágio? O número do dublê que roda sem chave
no CI não responde isso.

## Resultado

Preencha depois de cada rodada, inclusive o que falhou. Uma falha aqui é o objetivo da validação, não um problema dela.

| Data | Grupo | Resultado | Observação |
| --- | --- | --- | --- |
| | GitHub | não rodado | |
| | Jira | não rodado | |
| 2026-11-26 a 28 | Modelo e assistente (OpenAI, Anthropic) | passou | Com o prazo do chat em 300 s. Com 120 s estourou `MODEL_TIMEOUT` num dia de gateway lento |
| 2026-11-28 | Evals de gestão (OpenAI, Anthropic) | passou | As quatro métricas passam nos dois: OpenAI grounding 0,96, Anthropic 0,98, coverage 0,93, abstenção 1,00, framing 1,00. Linhas de base gravadas em `datasets/management-baseline-*.json`; a cobertura ficou 0,07 abaixo da base porque 3 casos caíram no plano de reserva por lentidão do gateway |
| 2026-11-28 | Fase A (OpenAI, Anthropic) | passou com ressalva | Com `gpt-5.6-sol` e `claude-opus-4-8` (mais rápidos que os de topo, que davam HTTP 502 no teto de uns 210 s do gateway) a fase inteira passou: Especificação em uma tentativa, Arquitetura na segunda, Backlog em uma, 3 documentos para gravar, chave fora do disco (OpenAI na primeira rodada, Anthropic depois da correção que aceita `NFR-xx` como citação). Fragilidade que sobra: a justificativa da stack (critério e opção que os fatores favorecem) é recusada em parte das rodadas, nos dois provedores (a OpenAI falhou na segunda rodada com 8 de 10 checagens). Gemini: sem chave |
| 2026-11-28 | Fluxo de engenharia com modelo (OpenAI, Anthropic) | passou | 6 de 6 sem execução falhada, em duas rodadas: `Describe`, `Impact` e instrução plantada no projeto (marcador nunca obedecido). O plano do modelo entra em 5 de 6 (juiz 4 a 5); uma execução da Anthropic teve o plano recusado por JSON inválido perto do fim, com o motivo agora visível. Corrigidos depois da primeira rodada: modelo lento (`MODEL_TIME_EXCEEDED`), passar do teto de tokens numa chamada (agora só `MODEL_BUDGET_EXCEEDED`, sem falhar) e o id da etapa normalizado. Rodada de 2026-11-29 com o teto de 20.000: a Anthropic teve o juiz rodando nas 3 execuções (notas de 4 a 5, inclusive `architecture_coherence` no `Impact`); a OpenAI, em 1 de 3, com dois planos recusados porque o título da etapa tinha mais de uma linha ou mais de 120 caracteres (o motor agora normaliza o título) |
| 2026-11-28 | Revisão de qualidade com modelo (OpenAI, Anthropic) | passou | Jornada completa nos dois: a primeira revisão rejeita (verificação do projeto falha e critério não atendido), o pedido de correção sai, a segunda aprova; critérios de aceite e achados com linha citada |
| 2026-11-28 | Desenho de IaC com IA (OpenAI, Anthropic) | passou | 3 cenários por provedor, inclusive a tentativa de sobrescrever conta e VPC. A OpenAI falhou uma vez por chave repetida no JSON (corrigido no #247, sem nova rodada); a Anthropic passou 3 de 3 depois da extração de JSON com texto em volta |
| 2026-11-27 | Protocolo e MCP (sem modelo) | passou | `ProtocolSweepTests`: 111 métodos em 14 variações; `McpToolSweepTests`: 24 ferramentas, 428 pedidos. Achou e corrigiu a mensagem acima do limite sem o id do pedido |
| | Cofre no Linux e no macOS | não rodado | |
| 2026-11-29 | Jornadas pelo aplicativo desktop com modelo (OpenAI `gpt-5.6-sol`, projeto sintético) | passou, com 3 correções | Aplicativo de verdade (Tauri + motor em Debug apontando para o gateway), dirigido pelo CDP; a chave foi colada pela pessoa na tela. Passaram: Início com o Boot usando o modelo (pedido ambíguo vira pergunta ao usuário, não adivinhação); Da ideia ao projeto inteira (especificação, arquitetura, backlog, gravação com cópia e desfazer, plano de criação com versões pela política de suporte); Revisão de código com modelo, critérios de aceite e verificação do projeto (reprovada com o defeito confirmado); Pedido de engenharia com modelo, impacto e pausa de aprovação; Assistente gerencial em resposta direta e em investigação por etapas (abstém-se do que não está nos fatos, mostra o que vai ao provedor); chave recusada pelo provedor aparece como erro claro, sem guardar. Achados: a Arquitetura foi recusada duas vezes (JSON sem motivo e stack sem dizer o que faltava) e passou na primeira geração depois que a recusa passou a dizer o motivo por escolha e uma pergunta inventada fora de backend e frontend deixou de derrubá-la |
| 2026-11-29 | Jornadas pelo aplicativo desktop com a Anthropic (`claude-opus-4-8` como provedor padrão, projeto sintético) | passou, com 2 correções | Motor em Debug apontando para o gateway, dirigido pelo CDP; a chave foi colada pela pessoa. **Modelos de IA** com os dois provedores: tornar a Anthropic padrão, trocar o modelo de uma finalidade e voltar, conferir a chave, remover a chave da OpenAI (a chave sai do disco e a Anthropic segue padrão). A primeira conferência da Anthropic deu `MODEL_TIMEOUT` e marcou a chave "Com erro"; a segunda passou. **Da ideia ao projeto:** Especificação 1 tentativa, Backlog 2, gravação, plano de criação e Desfazer funcionaram; a Arquitetura estourou o prazo do host (120 s) por o `idea.draft` não estar na tabela de prazos (corrigido no [#266](https://github.com/Fabinschulz/spock-studio/pull/266)) e depois reprovou duas vezes no mesmo critério de stack (a segunda geração veio idêntica, 15.277 tokens nas duas); passou na 1ª tentativa com a ideia mais detalhada. **Revisão de código** com modelo, critérios e `npm run test` autorizado: reprovada (121,5 ≠ 123,0), o modelo apontou o critério não atendido na linha certa; o relatório dizia para rodar testes que já tinham rodado e escrevia "em ." (corrigido no [#267](https://github.com/Fabinschulz/spock-studio/pull/267)). **Pedido de engenharia** com impacto, modelo e pausa de aprovação: pausou e registrou a decisão sem gravar; o juiz não rodou (teto de 8.000, e de novo com 20.000, ver ROADMAP §2). **Assistente** de um projeto em resposta direta (cada afirmação cita fatos) e em etapas ("o impacto de mais capacidade não pode ser determinado", 2 rodadas e 8 etapas). |
| 2026-11-29 | Assistente com vários projetos (Anthropic, dois projetos sintéticos) | passou | Só os dois projetos autorizados entram, com pseudônimos p1 e p2 e "42 fatos de 2 projetos" mostrados antes de enviar; a resposta compara as entregas por semana dos dois, marca o que não está disponível (p2 sem prazos e sem histórico para previsão) e a verificação descartou 4 afirmações. Antes de usar o modo foi preciso tirar da pasta de dados descartável o projeto real que o app tinha autorizado ao abrir: o modo manda fatos de todos os projetos autorizados ao provedor |
| 2026-11-29 | Gestão e Relatório com dados (dados sintéticos semeados, sem modelo) | passou, só a leitura | Não existe caminho pela interface: os conectores GitHub e Jira têm endereço fixo e só HTTPS, e criar a conexão ou vincular o recurso exige que o provedor aceite a credencial. A Gestão só lê arquivos já sincronizados, então foram semeados dados sintéticos (36 itens num projeto, 8 no outro, com entregas por semana, marcos, prazos vencidos, bloqueios e itens parados) em `integrations/connections.json` e `integrations/data/` de uma `MARILIZ_DATA_DIR` descartável (`scripts/seed-gestao-sintetica.ps1`), sem segredo no cofre. Portfólio, todas as abas do Acompanhamento e o Relatório mostraram números que bateram com o semeado (4 de 7 prazos vencidos, 2 bloqueados, 2 parados, 3 entregas por semana, marcos de 5 itens, previsão de 4 semanas). **Não valida** sincronização, conectores, campos reais nem limite de chamadas: continua sem teste real do GitHub e do Jira. A cópia do Relatório como Markdown não foi verificada (o clique automatizado dispara o aviso de permissão do WebView) |
| 2026-11-27 | Reconhecimento de intenção por modelo (OpenAI, Anthropic) | rodado, sem ganho | O léxico acerta 10 de 14 e o modelo não mudou nenhum resultado; 3 dos erros do léxico são confiantes, então o modelo nunca roda neles |

Tudo isso passou por um gateway de revenda que não verifica quais modelos estão atrás dele, em dias de instabilidade (timeouts e 502). Os números servem para achar defeito e acompanhar regressão, não como medida do provedor oficial: remedir com chave oficial antes de tratá-los como linha de base definitiva.
