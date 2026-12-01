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

Com modelo (**envia o diff de cada commit ao provedor e gasta tokens**; só roda com a chave no terminal de quem roda, e a chave nunca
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

**Falta medir com modelo.** É a medição que diz se a revisão por modelo, sozinha e depois com mais contexto, sai do zero. Ela precisa
da chave do dono no terminal (comando acima) e gasta tokens.

## Como isto guia o resto

Qualquer ganho de qualidade da revisão (contexto no modelo, especialistas por dimensão, regras mineradas) deve ser medido contra
esta linha de base, rodando o mesmo conjunto antes e depois, e só vale como ganho se o recall subir sem o alarme em controles subir
junto.
