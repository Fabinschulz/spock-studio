# Evals

Medições que viram gate nos testes e, quando alguém as grava, entram no histórico (`history.jsonl`, uma linha por
medição, com a data). O histórico mostra a tendência; o teste só diz se a meta do dia foi atingida.

| Eval | O que mede | Dataset | Gate | Gravar no histórico |
| --- | --- | --- | --- | --- |
| Recuperação sintética | Recall@k e MRR num corpus pequeno | `datasets/recall.json` | `tests/test_recall_eval.py` | não grava |
| Recuperação no próprio Spock | Recall@5, MRR e trechos de teste no topo; com `--compare-relations`, sem o mapa, com o par teste e arquivo testado e com o reforço de vizinhos | `datasets/spock-questions.json` | manual | não grava |
| Mapa estrutural no próprio Spock | Recall e precisão das relações (usa, é usado por, testes) e armadilhas (homônimo, nome só em comentário), contra um gabarito escrito à mão; lacunas conhecidas à parte | `datasets/spock-relations.json` | manual (as regras têm gate em `tests/test_structure.py`) | não grava |
| Impacto no próprio Spock | Recall e precisão do impacto (o 1 salto de hoje e `reach` nas profundidades 1 a 3, com os tetos padrão e no máximo) por força e por linguagem, contra o que 80 PRs e commits do Spock de fato alteraram, com o índice da revisão anterior a cada mudança; veredito do critério de aceite da fase 4; orçamento de tempo de `reach` em 10.000 arquivos. Co-alteração é proxy, não verdade (documento 6, seção 7) | `datasets/impact-cases.json` | `tests/test_impact_gate.py` (piso e catraca por método e linguagem, veredito fixado; a medição leva 3 a 4 minutos e fica guardada em pasta temporária; pula sem as revisões do gabarito) e o orçamento de tempo com `SPOCK_IMPACT_BUDGET=1` | `python -m evaluations.impact --record` (de `intelligence/`; `--budget` mede o tempo e `--build` refaz o gabarito) |
| Camada de qualidade (4.8) | Recall e precisão da relação `tests` (a base do sinal "sem teste": o complemento do recall é a taxa de falso "sem teste") contra o gabarito de `relations`; e, no repositório, o censo de disparos de `size`, `complexity` e `untested` por linguagem com o churn de quem dispara contra o de quem não dispara. Co-alteração é proxy, não defeito (documento 6, seção 7.5) | o gabarito de `datasets/spock-relations.json` e o próprio repositório | `tests/test_quality_gate.py` (piso do recall da direção `tests` no corpus em 1,0 e da precisão em 0,88; o censo só roda no índice sintético) | não grava (`python -m evaluations.quality` mede a relação; `--census` faz o censo, leva cerca de 1 minuto no Spock) |
| Referências da Organização | Recall@3, MRR e contaminação (trecho de outra stack), com e sem o filtro de stack | `datasets/references.json` sobre `datasets/reference-corpus.json` | `tests/test_reference_eval.py` (recall@3 ≥ 0,8 e contaminação 0) | `python intelligence/evaluations/references.py --record` |
| Análise de arquitetura | Violações esperadas encontradas e falsos positivos, contra um gabarito | `datasets/architecture.json` | `ArchitectureEvaluationTests` (recall 1 e nenhum falso positivo) | `MARILIZ_RECORD_EVALS=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter ArchitectureEvaluationTests` |
| Revisão de código | Defeitos esperados encontrados e falsos positivos, pelo caminho inteiro (git, leitor, detectores, juízes), contra um gabarito escrito à mão; só impede regressão | `datasets/code-review.json` | `CodeReviewEvaluationTests` (recall 1 e nenhum falso positivo) | `MARILIZ_RECORD_EVALS=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter CodeReviewEvaluationTests` |
| Conformidade com o Harness | Quebras esperadas das regras e skills que o Harness gravou, em 42 diffs sintéticos (.NET e TypeScript/React), contra um gabarito à mão. O gate passa os casos pela rubrica e pela pergunta ao modelo com um dublê que devolve o gabarito e citações defeituosas: só impede regressão da conferência mecânica da citação (aceita o que está bem formado, descarta e conta o resto, falha nunca vira aprovação). Não mede a qualidade do julgamento do modelo, que exige rodada com chave real (H0-7). Formato em [CONFORMIDADE_DO_HARNESS.md](../../docs/quality/CONFORMIDADE_DO_HARNESS.md), seção 6.4 | `datasets/harness-conformance.json` | `HarnessConformanceDatasetTests` (integridade, sem modelo) e `HarnessConformanceGateTests` (aceite do gabarito e descarte das citações defeituosas em 100%, zero falso aceite) | `MARILIZ_RECORD_EVALS=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter HarnessConformanceGateTests` (suite `harness-conformance`) |
| Gestão | Fatos e agrupamentos dos relatórios gerenciais | `datasets/management.json` | `tests/test_management_eval.py` | não grava |
| Perguntas da IDE | Recall@k, MRR, tokens e recall por mil tokens da busca (Python) e do pacote do `ContextEngine` (motor), com a ordem por pergunta ligada e desligada, os tetos por canal e orçamentos apertados; conhecimento superado nunca entra | `datasets/ide-questions.json` (42 perguntas) sobre `datasets/ide-project/` (projeto sintético) e o próprio Spock; `datasets/ide-replay.json` é a busca que o motor repete | `tests/test_ide_questions.py` (mínimo de 30, respostas existentes, sem id repetido, piso da busca, replay em dia) e `ContextIntentsTests.Questions.cs` (nada aposentado no pacote, teto, piso do pacote) | não grava (`python intelligence/evaluations/ide_questions.py`; `MARILIZ_EVAL_REPORT=<arquivo>` no teste do motor) |
| Canal vetorial (PoC da PB-8) | Recall@1/3/5/10, hit@k e MRR da busca lexical, só do vetor (`multilingual-e5-small`, cosseno) e do híbrido (RRF), por tipo, mais tempo, tamanho e memória do vetor; quem a busca erra e o vetor resgata | os mesmos 42 de `ide-questions.json`, ou o dataset de um projeto real (próxima seção) | nenhum: é medição fora do produto, com dependências opcionais; `tests/test_ide_questions_vector.py` roda sem modelo e sem rede | não grava (`python intelligence/evaluations/ide_questions_vector.py --model-dir PASTA --output ARQUIVO.json`) |
| Validador do dataset de um projeto real | Forma do arquivo, resposta esperada que não existe no projeto (ou que o índice não lê), ids e perguntas repetidos | `datasets/ide-questions-external.template.json` (modelo) | `tests/test_ide_questions_external.py` | não grava |

O corpus de referências é gerado pelo motor a partir dos documentos `@reference/` que ele indexa. Mudou a pasta
`docs/organizacao`? Regenere com `MARILIZ_UPDATE_GOLDEN=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter
ReferenceCorpusTests` e rode o eval de referências; o teste `ReferenceCorpusTests` falha enquanto o corpus estiver velho.

Os casos de arquitetura reproduzem a forma dos repositórios de referência do catálogo (ids como `NET-DOC`, `EMP-BE`), sem o
código deles e sem nome de organização.

Os datasets foram escritos por quem conhece o catálogo: as perguntas tendem a usar as palavras dele. Uma pergunta real que
fale de outro jeito e não ache o padrão vira caso novo.

## Dataset de um projeto real (PB-8)

A decisão do canal vetorial pede um segundo projeto, de outra pessoa, com perguntas escritas por quem não conhece o corpus.
O dataset dele **fica fora do repositório** (fala de código que pode ser de terceiros ou privado) e o projeto também: o
executor lê a pasta no disco e nada é copiado para cá.

**O formato** (`rag.ide-questions.external.v1`; o modelo está em `datasets/ide-questions-external.template.json`):

```json
{
  "schema": "rag.ide-questions.external.v1",
  "project": {"name": "meu-projeto", "stacks": ["dotnet", "react"]},
  "cases": [
    {"id": "onde-fica-o-frete", "type": "structure",
     "question": "Onde o sistema calcula o frete?",
     "expect": ["src/Shipping/ShippingCalculator.cs"]},
    {"id": "quem-usa-o-cache", "type": "impact",
     "question": "Se eu mudar o CacheKeyBuilder, o que pode quebrar?",
     "expect": ["src/Orders/OrderService.cs", "tests/Orders/OrderServiceTests.cs"],
     "reject": ["README.md"],
     "focus": "src/Infra/CacheKeyBuilder.cs"}
  ]
}
```

| Campo | Tipo | Regra |
| --- | --- | --- |
| `schema` | texto | exatamente `rag.ide-questions.external.v1` |
| `project.name` | texto | qualquer nome, só para o relatório |
| `project.stacks` | lista de ids em minúsculas (opcional) | as stacks do projeto (`dotnet`, `react`...): como no motor, documento marcado com outra stack fica fora da busca; sem a lista nada é filtrado |
| `cases[].id` | texto | 2 a 64 caracteres entre letras minúsculas, dígitos e hífen; único no arquivo |
| `cases[].type` | texto | `structure` (onde fica, como funciona), `impact` (o que quebra, quem usa), `convention` (regra vigente), e `history` ou `decision` quando a resposta mora num arquivo (ADR, CHANGELOG, documentação). `release` e `library` não valem: dependem de documentos que o motor monta e só o projeto sintético simula |
| `cases[].question` | texto | a pergunta como a pessoa a faria, em português ou inglês, sem ajustar às palavras do código |
| `cases[].expect` | lista de caminhos, ao menos um | o que precisa aparecer: caminho relativo à raiz do projeto, com barra normal, de um arquivo que o git do projeto conhece e que o índice lê. Mais de um caminho vale como "todos": o recall da pergunta é a fração deles que aparece no topo |
| `cases[].reject` | lista de caminhos (opcional) | o que não pode aparecer no topo 5: um arquivo que só fala do assunto, sem depender dele (um comentário, um README). Conta como vazamento no relatório |
| `cases[].focus` | caminho (opcional) | o arquivo aberto na IDE quando a pergunta foi feita; hoje só documenta a pergunta |
| `cases[].note` | texto (opcional) | texto livre para quem lê o dataset |

**Como a resposta esperada é medida.** Cada caminho de `expect` é procurado nos 10 primeiros arquivos da resposta (vários trechos
do mesmo arquivo contam uma vez, na posição do primeiro): Recall@k é a fração de `expect` que aparece até o k, hit@k é "ao
menos um", e o MRR olha o primeiro que aparece. Não há resposta esperada "em branco": toda pergunta precisa ter onde estar.
Pergunta que o projeto não sabe responder não entra (não há negativa por ausência; a negativa é o `reject`).

**Como conferir o arquivo** (sem modelo, sem rede, sem dependências):

```powershell
python intelligence/evaluations/ide_questions_external.py C:\dados\perguntas-meu-projeto.json --root C:\projetos\meu-projeto
```

Aponta o que impede de medir: pergunta mal formada ou com campo desconhecido, tipo inválido, id repetido, pergunta repetida,
documento virtual (`@...`), caminho fora do formato, resposta esperada que **não existe** no projeto, a que o git conhece mas
o índice **não lê** (binário, extensão ou pasta bloqueada, arquivo vazio), o mesmo arquivo esperado e recusado. A pasta
precisa ser um repositório git. Sem `--root` só a forma é conferida. O modelo se confere de ponta a ponta contra o projeto
sintético: `--root intelligence/evaluations/datasets/ide-project/files`.

**Como medir** (a busca lexical não precisa do modelo; o vetor e o híbrido precisam, ver a seção de dependências opcionais abaixo):

```powershell
python intelligence/evaluations/ide_questions_vector.py --external C:\dados\perguntas-meu-projeto.json --root C:\projetos\meu-projeto --methods lexical
python intelligence/evaluations/ide_questions_vector.py --external C:\dados\perguntas-meu-projeto.json --root C:\projetos\meu-projeto --model-dir C:\modelos\e5 --output C:\dados
esultado.json
```

O executor valida o arquivo antes de medir e para se houver erro. As fontes do índice seguem as regras do motor (as do Spock):
arquivos do git, até 400.000 caracteres cada, extensões e pastas bloqueadas, `.md` primeiro.

### Dependências opcionais do canal vetorial

Nada disto entra em `requirements.lock`. Num venv de teste **fora do repositório** (CPython 3.14, o mesmo do produto; há roda `cp314`):

```powershell
uv venv C:\poc\venv --python 3.14
uv pip install --python C:\poc\venv\Scripts\python.exe --no-deps onnxruntime tokenizers numpy flatbuffers protobuf packaging
```

Os arquivos do modelo `intfloat/multilingual-e5-small` (licença MIT, ficha em huggingface.co/intfloat/multilingual-e5-small) ficam
numa pasta à parte: `onnx/tokenizer.json` e `onnx/model.onnx` (fp32, 470 MB) ou `onnx/model_qint8_avx512_vnni.onnx` (int8, 118 MB,
com `--model-file`). `--model-dir` ou `MARILIZ_E5_DIR` aponta para essa pasta. Sem as dependências ou sem a pasta, o executor sai
com código 2 e uma mensagem que diz o que falta; os testes que exigem o modelo são pulados.
