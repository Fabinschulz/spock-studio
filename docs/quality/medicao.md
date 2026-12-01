# Medição da revisão

> Como medir o que a revisão pega de defeito de verdade, e a linha de base de 2026-11-30. Sem esta medição, "a revisão é boa" não é
> uma afirmação que se possa provar nem comparar com nada.

## Método

Pelo SZZ, sobre o histórico do próprio repositório do Spock (que é público):

1. `scripts/quality-eval/mine_szz.py` acha os commits de correção pontual (`fix:`, até 6 arquivos de código e 80 linhas removidas).
2. As linhas que cada correção removeu são rastreadas (`git blame`, no pai da correção) até o **commit que as introduziu**.
3. Cada commit introdutor vira um **caso com defeito**: as linhas são o defeito conhecido. Commits sem defeito conhecido, com o mesmo
   perfil de tamanho, viram **controles**.
4. A revisão roda sobre cada commit, no modo `commit` (contra o primeiro pai), e a medição compara o que ela apontou com as linhas.

O conjunto fica em `intelligence/evaluations/datasets/review-szz-spock.json` (só ids de commit, caminhos e números de linha; nenhum
conteúdo de código, mensagem de commit nem caminho local). Foi conferido que as 430 linhas são linhas adicionadas no commit que
dizem introduzir.

## O que cada número quer dizer

- **Recall:** dos commits com defeito, quantos tiveram um apontamento **na linha** corrigida depois (exata, ou até 3 linhas), ou ao
  menos **no arquivo**. Também por defeito (cada linha conta).
- **Precisão histórica (piso):** dos apontamentos nos commits com defeito, quantos caíram numa linha corrigida depois. É um **piso**:
  um apontamento fora dessas linhas pode ser um defeito real que ninguém corrigiu ainda.
- **Alarme em controles (teto de falso positivo):** dos commits sem defeito conhecido, em quantos a revisão apontou algo. É um
  **teto**, pela mesma razão: o controle pode ter um defeito que ninguém achou.
- **Por regra** e **uso do modelo** (tokens), separando o que os detectores e o que o modelo apontaram.

Limites do método, que valem para todo número: o SZZ é ruidoso (uma linha removida por uma correção nem sempre era defeituosa; boa
parte é refatoração), só vê defeitos que alguém corrigiu depois, e o repositório é pequeno e de uma equipe. Os números comparam
versões da revisão entre si; não provam qualidade absoluta, e nenhum substitui uma pessoa classificando os achados.

## Como rodar

Sem modelo (não envia nada para fora, leva cerca de 1,5 min no histórico do Spock):

```powershell
$env:MARILIZ_MEASURE = '1'
$env:MARILIZ_EVAL_OUT = 'C:\caminho\da\pasta'
dotnet test runtime/tests/Mariliz.Application.Tests --filter "FullyQualifiedName~ReviewMeasurementTests.Linha_de_base"
```

Com modelo (**envia o diff de cada commit e o código ao redor de cada alteração ao provedor e gasta tokens**; só roda com a chave no terminal de quem roda, e a chave nunca
é gravada). O padrão são 30 commits com defeito e 15 controles; `MARILIZ_EVAL_LIMIT` muda isso:

```powershell
$env:MARILIZ_MEASURE = '1'
$env:MARILIZ_LIVE_OPENAI_KEY = Read-Host 'Chave'   # ou MARILIZ_LIVE_ANTHROPIC_KEY
dotnet test runtime/tests/Mariliz.Application.Tests --filter "FullyQualifiedName~ReviewMeasurementTests.Com_a_OpenAI"
```

Para outro repositório: `python scripts/quality-eval/mine_szz.py --repo <pasta> --out <arquivo>` e `MARILIZ_EVAL_REPO` e
`MARILIZ_EVAL_DATASET` apontando para eles. O relatório sai em Markdown e em JSON.

## Linha de base, sem modelo (2026-11-30)

88 commits com defeito (430 linhas) e 60 controles, no histórico do Spock até o commit $sha do master. Todas as 148
revisões rodaram.

| | Resultado |
| --- | --- |
| Recall, linha exata | **0 de 88** (0%) |
| Recall, até 3 linhas | 0 de 88 (0%) |
| Recall, mesmo arquivo | 2 de 88 (2,3%) |
| Defeitos apontados | 0 de 430 |
| Precisão histórica | 0 de 12 apontamentos |
| Commits com defeito reprovados | 0 de 88 |
| Controles com algum apontamento | 0 de 60 (0%) |

O que isto diz: **os detectores determinísticos não pegam os defeitos que de fato foram corrigidos depois**, e quase não falam
(12 apontamentos em 88 commits, 0 em 60 controles). Bate com a medição anterior em outro repositório (0 de 1.095 linhas). As
correções do Spock são de comportamento (protocolo, contratos, texto da tela, ordem de operações), fora dos padrões que as regras
`QR-*` procuram. O silêncio nos controles é bom, mas só vale como qualidade se a revisão também pegar alguma coisa.

**Tentativa com modelo em 2026-11-30, sem resultado.** Por um gateway de revenda de teste (identidade do modelo não verificada), em quatro rodadas o gateway aceitou a chave e listou os modelos, mas respondeu **502** a todo modelo que ele mesmo lista (`claude-opus-4-8`, `claude-opus-5-5`, `gpt-5.6-sol`, `gpt-6-sol` e outros) e **400** aos demais; a lista de modelos oferecidos mudou de 73 para 20 entre duas rodadas. Nenhuma revisão usou o modelo, então nada foi medido. A medição passou a registrar, por revisão, se o modelo rodou ou o código da falha, e o teste com modelo falha se o modelo não rodou em nenhuma; sem isso, a primeira rodada parecia um modelo que não achou nada.

## Primeira medição com modelo (2026-12-01)

Pelo Claude Code CLI (`sonnet`), com o login de uma organização, sem chave de API (a conexão por gateway de revenda falhou, acima). 10
commits com defeito (58 linhas) e 5 controles, escolhidos espalhados pelo conjunto. O modelo respondeu em **15 de 15** revisões.

| | Só detectores | Com o modelo |
| --- | --- | --- |
| Recall, linha exata | 0 de 10 | **0 de 10** |
| Recall, até 3 linhas | 0 de 10 | 0 de 10 |
| Recall, mesmo arquivo | 1 de 10 | **6 de 10** (5 pelo modelo) |
| Defeitos apontados (de 58 linhas) | 0 | 0 |
| Apontamentos nos commits com defeito | 7 | 36 (0 em linha corrigida depois) |
| Controles com algum apontamento | 0 de 5 | **5 de 5** (todos do modelo) |
| Reprovações | 0 | 0 (o modelo nunca bloqueia, por desenho) |

O que isto diz, com a cautela de uma amostra de 10:

- O modelo **acha o arquivo certo em 5 de 10 commits** (os detectores, em 1 de 10), mas **não acerta a linha**: nenhum apontamento caiu
  a menos de 9 linhas de uma linha corrigida depois (a menor distância, nos 9 pares do mesmo arquivo). Ele aponta pontos plausíveis nos arquivos alterados, não o defeito que a história
  mostrou. Sem classificar os achados à mão, não dá para dizer quantos dos 36 apontamentos eram defeitos reais que ninguém corrigiu.
- **Alarme alto:** em 5 de 5 controles o modelo apontou algo (média de 2,6 apontamentos por commit). Se esses controles não têm defeito, é
  ruído; se têm, é recall escondido. A medição não separa as duas leituras.
- O custo é alto: **553 mil tokens de entrada e 13 mil de saída para 15 revisões** (cerca de 37 mil por revisão), quase tudo contexto do
  próprio Claude Code, que o CLI carrega a cada chamada. Pela API de mensagens o gasto seria uma fração disso.
- O CLI é um agente, não a API: sem limite de tokens de saída nem modo JSON. Este número comparado ao de um modelo pela API não é
  equivalente.

### Segunda rodada e classificação à mão (2026-12-01)

Mesmo conjunto (10 commits com defeito e 5 controles), mesmo modelo, mesmo caminho. O modelo não é determinístico, e a segunda rodada
deu outros achados:

| | Rodada 1 | Rodada 2 |
| --- | --- | --- |
| Recall na linha exata | 0 de 10 | 1 de 10 |
| Recall no mesmo arquivo | 6 de 10 | 7 de 10 |
| Apontamentos do modelo (com defeito + controles) | 42 | 54 |
| Controles com algum apontamento | 5 de 5 | 5 de 5 |
| Tokens de entrada e de saída | 553 mil e 13 mil | 539 mil e 18 mil |

O recall de linha mudou de 0 para 1 de 10 sem nenhuma mudança no código: **a diferença entre rodadas é do tamanho da diferença que
se quer medir**, então uma amostra desta não separa uma melhora de uma variação. Repetir a mesma configuração várias vezes é parte da
medição, e não só o conjunto maior.

**Classificação à mão** de 20 apontamentos da segunda rodada, sorteados (no máximo 2 por commit; 14 em commits com defeito e 6 em
controles), por uma pessoa que viu o título, a explicação e o trecho do arquivo no commit revisado
(`scripts/quality-eval/sample_findings.py` monta a folha). Marcas: **R** defeito ou risco real que valeria apontar, **N** ruído, **?** não
dá para decidir com aquele trecho.

| | Real | Ruído | Não sei | Total |
| --- | --- | --- | --- | --- |
| Commits com defeito conhecido | 5 | 2 | 7 | 14 |
| Controles | 2 | 1 | 3 | 6 |
| **Todos** | **7 (35%)** | **3 (15%)** | **10 (50%)** | **20** |

- **Precisão real:** 7 dos 10 apontamentos decididos são reais (**70%**). Contando os "não sei" como o pior e o melhor caso, a
  precisão está entre **35% e 85%**; com metade da amostra sem decisão e só 20 itens, o intervalo é largo.
- **A precisão histórica era um piso muito baixo.** Das linhas apontadas nos commits com defeito, só 1 de 48 caiu numa linha corrigida
  depois (2,1%), mas 5 dos 7 apontamentos decididos nesses commits foram julgados reais. O modelo acha problemas que a história não
  mostra como corrigidos (ou que foram corrigidos de outro jeito, em outro lugar). O SZZ mede o recall de forma conservadora e a
  precisão de forma ainda mais conservadora.
- **Os controles não são limpos.** 2 dos 3 apontamentos decididos nos controles foram julgados reais. Um controle "sem defeito
  conhecido" pode ter defeito que ninguém corrigiu, então o alarme de 5 de 5 não é só ruído: parte é achado verdadeiro.
- **Metade da amostra ficou "não sei".** Quando uma pessoa não consegue decidir só com o título, a explicação e nove linhas de
  código, o apontamento custa caro de conferir. Isso é um problema de qualidade da revisão em si, e nenhum dos números acima o capta:
  a revisão ainda precisa dizer *por que* o trecho é um problema de modo que dê para decidir depressa.
- **Os reais são de tipos recorrentes:** acesso sem garantia (`!` e `.join` em valor que pode faltar), chamada que pode lançar sem
  tratamento na inicialização, estouro de pilha com `Math.max(...)` sobre muitos itens, estado que fica velho quando a seleção muda,
  custo quadrático. Os ruídos foram: código "aberto sem fechamento" que fechava fora do trecho mostrado, "string não terminada" num
  arquivo que compila e uma preocupação de corrida entre chamadas que a pessoa julgou irrelevante.

Limites: 20 itens, uma pessoa só, uma rodada, e o conjunto de commits é pequeno e de uma equipe. Os números orientam; não provam.

**Falta:** rodar o conjunto inteiro (30 ou mais commits) e repetir a rodada para medir a variação, classificar uma amostra maior (e com
mais de uma pessoa nos "não sei"), e medir de novo com contexto do repositório no modelo, para ver se os "não sei" e o ruído caem. O
executor pelo CLI é o teste `ReviewMeasurementTests.Com_o_Claude_CLI` (variável `MARILIZ_CLAUDE_CLI` com o caminho do `claude.exe`,
`MARILIZ_EVAL_CLI_MODEL` para o modelo); o login é do `claude auth login` de quem roda, de preferência numa pasta de configuração
temporária (`CLAUDE_CONFIG_DIR`). O relatório em JSON agora guarda o título, a explicação e o trecho de cada achado.

### Com contexto no modelo (2026-12-01)

A revisão por modelo passou a receber, além do diff, o arquivo ao redor de cada alteração (janelas de linhas, com segredo mascarado
e arquivo sensível só com o diff), e cada achado precisa trazer o cenário em que falha (`trigger`); achado sem cenário é descartado.
Mesmo conjunto (10 commits com defeito e 5 controles), mesmo modelo, mesmo caminho pelo CLI, duas rodadas antes e duas depois:

| | Antes (2 rodadas) | Depois (2 rodadas) |
| --- | --- | --- |
| Modelo rodou | 15 de 15 | 15 de 15 |
| Recall na linha exata | 0 e 1 de 10 | 0 e 1 de 10 |
| Recall no mesmo arquivo | 6 e 7 de 10 | 5 e 3 de 10 |
| Apontamentos do modelo | 42 e 54 | 19 e 19 |
| Controles com algum apontamento | 5 e 5 de 5 | 2 e 3 de 5 |
| Tokens de entrada | 553 mil e 539 mil | 639 mil e 641 mil |

O volume caiu para menos da metade e o alarme em controles caiu junto; o recall por arquivo caiu, e o de linha não mudou. Os tokens
de entrada subiram cerca de 16%. Só com estes números não dá para dizer se o que saiu era ruído ou achado bom, então as duas amostras
foram classificadas **pelo mesmo revisor e pelo mesmo critério**.

**Classificação com leitura do código.** Quem classificou desta vez foi um agente de IA (Claude) lendo o código do commit revisado,
e não só o trecho de nove linhas: o arquivo inteiro, quem chama, o esquema que valida o dado, o teste que cobre o caso e, quando
existia, a correção posterior no histórico. Critério: **R** quando o mecanismo descrito existe no código e tem um gatilho plausível
em uso normal; **N** quando a afirmação é falsa, o comportamento é o documentado, ou o gatilho não é realista; **?** quando depende
de ver o aplicativo rodando. Vinte apontamentos de cada lado (a amostra de antes é a mesma que a pessoa classificou acima; a de depois
saiu das duas rodadas com contexto, no máximo 2 por commit e por rodada):

| | Real | Ruído | Não sei | Precisão entre os decididos |
| --- | --- | --- | --- | --- |
| Antes, sem contexto | 3 | 16 | 1 | 3 de 19 (16%) |
| Depois, com contexto | 7 | 12 | 1 | 7 de 19 (37%) |

- **A precisão subiu, mas a amostra não prova.** De 16% para 37% entre os decididos; com 20 itens de cada lado, uma diferença deste
  tamanho ainda cabe no acaso (teste exato de Fisher, p perto de 0,27). Na amostra de depois, dois itens são o mesmo achado nas duas
  rodadas; contando uma vez, são 6 reais em 18 decididos (33%).
- **O ganho principal é menos ruído, não mais achado.** Projetando a fração da amostra sobre o volume de cada rodada: antes, cerca de
  8 reais em 54 apontamentos (uns 46 de ruído); depois, cerca de 7 reais em 19 (uns 12 de ruído). Quem lê o relatório confere um
  terço do que conferia para chegar a quase a mesma quantidade de achado real.
- **Os reais de depois** (7): exceção fora da lista tratada que deixava a execução presa como "em andamento" (o histórico confirma:
  o código atual trata `JsonException` e tem um `catch` geral); varredura de recuperação na partida do motor fora do `try`, em que
  uma falha de E/S num diário impede o motor de subir (apontado nas duas rodadas); releitura do arquivo do agente que falha e deixa
  na tela os rascunhos e as aprovações da leitura anterior; mensagem "declara 0 ajuste(s)" quando a seção `rules:` só tem item
  inválido; arrasto do divisor sem `pointercancel`; evento pendente com lacuna descartado sem nova recuperação.
- **Os ruídos de depois** (12) são de quatro tipos: premissa errada sobre código fora do que o modelo viu (prazo de chamada de 60 s
  lido como 120 s; "se o hook não descartar respostas antigas", e ele descarta); comportamento documentado tratado como defeito (a
  métrica de ancoragem só confere números, a tecla física do atalho); escala irreal (`Math.max(...)` com cem mil eventos numa
  execução); corrida teórica que exige o cliente agir às cegas.
- **O revisor muda o número mais do que o contexto.** Na amostra de antes, a pessoa tinha decidido 10 itens (7 reais, 3 ruídos) e
  deixado 10 como "não sei". Lendo o código, o agente concorda com 4 dessas 10 decisões e discorda de 5 (todos reais para a pessoa e
  ruído para o agente: o esquema garante a lista, o id procurado é uma constante do próprio módulo, o custo quadrático é sobre dezenas
  de itens). A "precisão de 70%" de antes caía para 16% com o critério mais estrito. **Precisão classificada só se compara entre
  amostras julgadas pelo mesmo revisor com o mesmo critério.**
- **"Não sei" caiu de 50% para 5%, mas isso mede o revisor, não a revisão.** A pessoa via nove linhas; o agente leu o repositório.
  O que o cenário obrigatório mudou de fato é que cada achado agora diz o que conferir, e foi isso que permitiu refutar 12 deles
  depressa.

Limites: um revisor só, e é um modelo julgando a saída de um modelo da mesma família (o viés esperado seria a favor; o resultado saiu
mais estrito que o da pessoa, mas o risco continua); 20 itens por lado; duas rodadas por lado; 10 commits com defeito de uma equipe
só. A classificação do agente não foi conferida por uma pessoa.

**Falta:** uma pessoa conferir a classificação do agente (ao menos os 7 reais e uma amostra dos ruídos); rodar o conjunto inteiro; e
atacar o tipo de ruído mais comum, a premissa errada sobre código que o modelo não viu (dar ao modelo a definição do que ele cita, ou
exigir que o achado diga o que não pôde conferir).

## Como isto guia o resto

Qualquer ganho de qualidade da revisão (contexto no modelo, especialistas por dimensão, regras mineradas) deve ser medido contra
esta linha de base, rodando o mesmo conjunto antes e depois, e só vale como ganho se o recall subir sem o alarme em controles subir
junto.
