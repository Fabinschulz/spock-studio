# PB-8: especificação do canal vetorial baixado sob demanda

Estado: **especificação guardada, nada implementado: decidido em 2026-12-06 não construir o canal vetorial agora** (ganho pequeno
depois do canal de menção e custo que não se paga; ver [README, "Decisão"](README.md)). O que segue descreve o caminho caso a decisão
seja reaberta com ganho medido. Escrita em 2026-12-06 depois da PoC de medição
([README, "PoC do canal vetorial"](README.md)). O dono escolheu "baixar sob demanda" como o caminho a preparar entre as opções de
custo (subir o teto, baixar sob demanda, computar no motor .NET, não valer). Isso prepara o caminho; não decide construí-lo.

**Condição para sair do papel.** O canal só entra se o ganho se confirmar (D3 da ADR-0001: vetor só com ganho medido em 30 perguntas
ou mais, em dois ou três projetos). O dataset agora tem 62 perguntas em três projetos: um sintético, o Spock e um serviço real do
dono. No projeto real (20 perguntas, int8) o híbrido resgata 4 das 13 que a busca erra e perde 2 (p = 0,69); somando os três, 10
resgatadas e 2 perdidas (p = 0,039, soma feita depois de ver os resultados, sem correção para comparações múltiplas). A direção se
repete, a grandeza é pequena e não está separada do acaso no projeto real. Depois do canal de menção, que entrou no lexical
em 2026-12-06 sem custo de runtime, o vetor soma menos: das 18 perguntas que o lexical ainda erra nas 62, o híbrido resgata 7 e
perde 2 (p = 0,18), e o ganho em Recall@5 sobre o lexical cai de 0,130 para 0,078. O que conta como "confirmar" é do dono; este documento
não fixa limiar. Se o resultado não confirmar, nada daqui é construído e o glossário pt-en segue como o único canal além do
lexical. Números e ressalvas em [README, "O projeto real"](README.md).

**O que muda e o que não muda.** Nada do que está descrito aqui altera o instalador, `requirements.lock`,
`scripts/package-intelligence.py`, o teto `PACKAGES_BUDGET` (30 MiB) ou o `SCHEMA_VERSION` (5) antes da implementação. A
implementação, se vier, sobe o `SCHEMA_VERSION` uma vez, com a tabela nova (seção 6).

## 1. Princípios

1. **Desligado por padrão e com consentimento.** Nada é baixado sem a pessoa ligar a busca semântica, vendo o que será baixado, de
   onde e o tamanho.
2. **O lexical sempre responde.** Baixando, indexando, falhando ou desligado, a busca de hoje responde como responde hoje. O vetor
   só acrescenta.
3. **Nenhum texto do projeto sai da máquina.** O único tráfego é o de arquivos públicos entrando. As requisições levam URL fixa,
   sem parâmetro que identifique pessoa, projeto ou conteúdo, e um identificador genérico de cliente (ADR-0008: local primeiro, sem
   telemetria).
4. **Nada baixado é executado sem verificação.** Cada arquivo tem hash SHA-256 fixado no código do motor, conferido durante o
   download e de novo antes de usar.
5. **Nada vai para o PATH nem para a pasta do projeto.** Mesma regra das ferramentas gerenciadas (`OfficialReleaseToolchain`).

## 2. O que baixa

Três grupos de arquivos, todos públicos. Os tamanhos e hashes dos arquivos do modelo foram medidos na PoC (revisão `614241f6` do
repositório oficial do modelo; o hash completo da revisão, de 40 caracteres, entra na implementação, conferido na ficha). As
rodas do runtime não foram baixadas de novo para esta especificação: seus hashes por plataforma são fixados na implementação, a
partir do que o PyPI publica para a versão escolhida.

| Grupo | Arquivo | Tamanho | SHA-256 |
| --- | --- | ---: | --- |
| Modelo (padrão) | `model_qint8_avx512_vnni.onnx` | 118.346.824 bytes (112,9 MiB) | `dd476dd0c2514e9b9be83aeb3853fac0763e0bdf4a71645407587d77c48a2d88` |
| Modelo (opcional, fp32) | `model.onnx` | 470.268.510 bytes (448,5 MiB) | `ca456c06b3a9505ddfd9131408916dd79290368331e7d76bb621f1cba6bc8665` |
| Tokenizador | `tokenizer.json` | 17.082.730 bytes (16,3 MiB) | `0b44a9d7b51c3c62626640cda0e2c2f70fdacdc25bbbd68038369d14ebdf4c39` |
| Runtime | rodas `onnxruntime`, `numpy`, `tokenizers`, `protobuf`, `flatbuffers` para o CPython e a plataforma do produto | a medir (em bytecode, sem fonte, 102,0 MiB no Windows) | por roda, fixado na implementação |

Observações que a implementação precisa respeitar:

- **O padrão é o int8.** Na PoC ele não perdeu qualidade mensurável contra o fp32 e custa um quarto do download. O fp32 só se for
  pedido; é uma decisão de produto, não técnica. O nome `avx512_vnni` é o do arquivo publicado: o que ele exige da CPU não foi
  verificado aqui, e a PoC rodou nele numa CPU em que funcionou. Plataformas e CPUs sem esse suporte são um risco aberto (seção 11).
- **O runtime é baixado como roda do PyPI**, não instalado com `pip` (o CPython empacotado não traz `pip`). A roda é um zip: a
  extração confere cada caminho contra a pasta de destino (sem `..`, sem caminho absoluto, sem link) antes de gravar.
- **O Windows foi o único medido.** Linux e macOS usam outras rodas (e o ONNX Runtime nativo é outro); o desenho vale, os números
  não.
- Licenças: o modelo é MIT (ficha oficial); `onnxruntime` MIT e `numpy` BSD-3-Clause pelo metadado do PyPI. As do `tokenizers`, do
  `protobuf`, do `flatbuffers` e dos pesos ONNX derivados **não passaram pela revisão de compliance**. A implementação não começa
  antes dessa revisão e, para o que for redistribuído, entra no inventário de licenças.

## 3. De onde baixa

Origens fixas, com HTTPS obrigatório. Nenhuma URL vem de uma resposta, de um arquivo do projeto ou de configuração da pessoa.

| Origem | Para quê |
| --- | --- |
| `huggingface.co` | modelo e tokenizador, na revisão fixada (`/<repo>/resolve/<revisão>/<arquivo>`) |
| `files.pythonhosted.org` | as rodas do runtime |

O download do modelo responde com redirecionamento (302) para a CDN do mesmo serviço (`us.aws.cdn.hf.co`, observado na PoC). Por isso a regra do
`OfficialReleaseToolchain` se repete aqui, com a lista de destinos permitidos escrita em código: sem redirecionamento automático,
no máximo 3 saltos, só HTTPS, só destino da lista. A lista exata (os domínios da CDN podem mudar de região, e o comportamento do
PyPI não foi observado nesta entrega) é conferida na implementação e coberta por teste com resposta simulada, inclusive com um
destino fora da lista, que precisa falhar.

## 4. Onde fica

Na pasta de dados do aplicativo, no mesmo desenho das ferramentas gerenciadas:

```
<dados>/tools/embeddings/<versão>/
    install.json        manifesto: versão do conjunto, arquivos, tamanhos e SHA-256, data, plataforma
    site/               rodas extraídas (entra no caminho de módulos só do processo de indexação e de busca)
    model/              modelo e tokenizador
```

`<versão>` é a versão do **conjunto** (modelo, tokenizador e runtime que andam juntos), não a do modelo: trocar qualquer peça cria
uma pasta nova. Regras herdadas do `OfficialReleaseToolchain`:

- Baixa numa pasta de preparação, confere, grava o `install.json` de forma atômica e só então move a pasta para o destino
  (`Directory.Move`). Uma queda no meio não deixa instalação pela metade.
- Antes de usar, o motor confere que os arquivos existem e que o hash bate com o manifesto. A conferência acontece ao começar uma
  indexação e ao carregar o modelo, não a cada consulta (o custo de hashear 113 MiB a cada início não foi medido).
- Versões antigas não são apagadas sozinhas: a pessoa remove (seção 9).

## 5. Estados e o que a pessoa vê

Um estado por projeto, mais um da instalação, expostos como já são os do índice lexical (no `bootstrap` e na tela Conhecimento):

| Estado | Significa | A busca responde |
| --- | --- | --- |
| Desligada | padrão; nada baixado | lexical |
| Baixando | arquivos entrando, com bytes baixados e total | lexical |
| Indexando | modelo instalado; embutindo os trechos do projeto, com feitos e total | lexical |
| Pronta | todos os trechos do projeto têm vetor do modelo atual | híbrido |
| Indisponível | falhou, com o motivo em palavras (sem rede, hash não confere, falta de espaço, plataforma sem roda) | lexical |

Recomendação, a confirmar com o dono: **enquanto "Indexando", responder só com o lexical**, e passar a híbrido só em "Pronta". Fundir
sobre uma parte dos trechos dá respostas que mudam de qualidade ao longo da primeira hora e que a PoC não mediu.

Consentimento: ligar mostra, antes de qualquer byte, a lista da seção 2 (nome, origem, tamanho total), diz que nenhum texto do
projeto sai da máquina e pede confirmação. O tamanho de download exibido é a soma real dos arquivos do conjunto escolhido.

## 6. Vetores no índice

Uma tabela nova no índice SQLite do projeto, aditiva, com o formato que a regra do Project Brain já pede (modelo e dimensão por
vetor):

```
vectors(chunk_id TEXT, model TEXT, dim INTEGER, content_hash TEXT, vec BLOB, PRIMARY KEY (chunk_id, model))
```

- **Refazer só o que mudou.** `chunks.content_hash` já existe. Um trecho é re-embutido quando não tem linha em `vectors` para o modelo
  atual ou quando o `content_hash` da linha difere do `chunks.content_hash`. Trecho que sumiu perde a linha.
- **Trocar o modelo reconstrói em segundo plano**, com o lexical respondendo, como a regra manda: as linhas do modelo antigo só são
  apagadas quando todas as do novo estão prontas.
- **Formato do vetor.** fp32 custa 1.536 bytes por trecho: no Spock (33.707 trechos) +70,4 MB (+70,6 %) sobre um índice de 99,8 MB.
  fp16 custaria +35,8 MB e int8 +19,6 MB, mas a **qualidade da busca em fp16 e em int8 armazenados não foi medida**. Começar em fp32 e
  só reduzir depois de medir no mesmo dataset.
- **`SCHEMA_VERSION`.** A tabela é nova e o resto não muda, mas o número sobe (de 5 para 6) na implementação, pelo mesmo caminho de
  migração que os anteriores usaram. Nada disso acontece antes.
- **A busca vetorial** é a da PoC: cosseno em numpy sobre os vetores elegíveis (sem `@activity/`, com o filtro de stack), 12 a 30 ms
  em 33.707 vetores. `sqlite-vec` não entra: não foi necessário.
- **A fusão** é a da PoC: RRF com k 60, pesos iguais, 50 candidatos de cada lado, depois o limite de 2 trechos por arquivo. Não foi
  ajustada e continua assim até haver medida.

## 7. Quem embute, e quando

- **O processo é o Python de inteligência de hoje**, com a pasta `site/` do conjunto no caminho de módulos só enquanto o canal está
  ligado. O motor .NET orquestra e não carrega o ONNX.
- **A primeira indexação passa do orçamento de segundo plano.** O `KnowledgeRefreshService` limita uma atualização em segundo plano a
  30 minutos (`BackgroundBudget`) e a espera em primeiro plano a 20 s (`ForegroundWait`); embutir o Spock levou 33,6 minutos (int8) e
  36,8 (fp32) numa máquina de 12 processadores lógicos. Portanto a indexação **tem de ser retomável**: grava os vetores em lotes
  (a PoC usa lote de 32), e a rodada seguinte continua de onde parou, sem refazer. O orçamento de 30 minutos passa a valer por
  rodada, não pelo total.
- **Ordem dos trechos:** os arquivos que a pessoa abriu ou alterou recentemente primeiro, os demais em seguida, para a pessoa ver o
  efeito sem esperar o projeto inteiro. A ordem não muda o resultado final.
- **Custo de máquina.** O pico de memória medido foi 2,0 a 2,2 GB ao fim de embutir o Spock, somando o índice lexical em
  construção, os 33.707 corpos e a matriz de vetores. Gravar em lotes e não segurar a matriz deve baixar isso, mas **não foi
  medido**. O número de threads do ONNX deve ser limitado por padrão para não tomar a máquina da pessoa (a PoC tem `--threads`; o
  efeito de um limite não foi medido).
- **Depois da primeira vez**, só os trechos que mudam são refeitos: uma alteração normal custa segundos, não minutos.

## 8. Auditoria e transparência

Ações novas no registro de auditoria, no estilo das existentes (`ide.index_refreshed`): ligar e desligar o canal, instalar o
conjunto (com versão, bytes e hashes), falha de verificação, indexação concluída (com contagem e duração) e remoção. Nomes
propostos: `embeddings.enabled`, `embeddings.disabled`, `embeddings.installed`, `embeddings.verify_failed`, `embeddings.indexed`,
`embeddings.removed`. Nenhum registro leva texto de projeto.

## 9. Remover

Há um comando e uma ação na tela que apagam a pasta `tools/embeddings/<versão>/` e as linhas de `vectors`, voltam o estado a
"Desligada" e deixam o lexical como está. Desligar sem remover mantém os arquivos e para de usar o vetor; religar não baixa de novo
se o conjunto continua íntegro.

## 10. Falhas

| Situação | Comportamento |
| --- | --- |
| Sem rede ou origem fora do ar | "Indisponível", com o motivo; tenta de novo só quando a pessoa pedir; o lexical responde |
| Hash não confere | apaga a pasta de preparação, não instala, registra `embeddings.verify_failed`; nunca "tenta mesmo assim" |
| Redirecionamento fora da lista, mais de 3 saltos, HTTP | falha como hash não conferido |
| Arquivo maior que o tamanho esperado | interrompe o download na hora, antes de gravar o excesso |
| Falta de espaço | confere o espaço livre contra o tamanho do conjunto mais uma margem antes de baixar e diz quanto falta |
| Plataforma sem roda para o CPython do produto | "Indisponível", dizendo qual plataforma; nenhum download parcial |
| Processo de indexação cai ou o aplicativo fecha | a próxima rodada retoma pelos lotes já gravados |
| `install.json` ou arquivo adulterado | "Indisponível" até a pessoa remover e baixar de novo |

## 11. O que não foi medido ou decidido

- Resultado no projeto real (a condição de tudo isto).
- Tamanho do download do runtime (rodas compactadas) por plataforma; só o bytecode no Windows foi medido (102,0 MiB).
- Linux e macOS: rodas, tamanhos e comportamento do ONNX Runtime. Suporte de CPU do arquivo int8 publicado fora da máquina medida.
- Qualidade da busca com vetores armazenados em fp16 ou int8.
- Pico de memória e efeito de limitar threads com a indexação em lotes.
- Custo de conferir o hash do modelo ao começar cada indexação.
- Revisão de compliance das licenças do `tokenizers`, do `protobuf`, do `flatbuffers` e dos pesos ONNX derivados.
- Decisões do dono: o limiar de "ganho confirmado"; fp32 como opção ou não; híbrido só em "Pronta" (recomendado) ou também em
  "Indexando"; se o canal nasce desligado para todos (recomendado) ou ligado por projeto.
- Peso do RRF, texto embutido com o caminho (`--passage path`) e expansão da pergunta para o vetor: seguem fora, como na PoC.

## 12. Critérios de aceite da implementação

Cada item vira teste; os de rede usam um servidor de teste local, nunca a internet.

1. Sem ligar o canal, nenhuma requisição de rede é feita e nenhum arquivo aparece em `tools/embeddings/`.
2. Ligar baixa só os arquivos da seção 2, nas origens da seção 3, e o `install.json` descreve exatamente o que foi baixado.
3. Hash diferente em qualquer arquivo, tamanho acima do esperado, redirecionamento fora da lista e roda com caminho `..` falham sem
   deixar instalação.
4. Uma queda no meio do download não deixa pasta de instalação utilizável.
5. Com o canal em qualquer estado diferente de "Pronta", a resposta da busca é idêntica byte a byte à de hoje.
6. A indexação interrompida e retomada termina com os mesmos vetores de uma indexação sem interrupção.
7. Alterar um arquivo refaz só os trechos dele; apagar um arquivo remove os vetores dele; trocar de modelo mantém o antigo até o
   novo estar completo.
8. Nenhuma requisição leva caminho, trecho ou nome de projeto; o registro de auditoria também não.
9. Remover apaga a pasta e as linhas de `vectors` e a busca volta ao lexical sem erro.
10. Em "Pronta", o executor de medição da PoC, apontado para o índice do produto, reproduz os números do híbrido medidos na PoC
    (mesma fusão, mesmos filtros), dentro da diferença que a versão do runtime explicar.

## 13. Referências

- [README do Project Brain, "PoC do canal vetorial"](README.md): resultado, custo e dataset.
- `intelligence/evaluations/ide_questions_vector.py`: o executor e a fusão que a implementação reproduz.
- `runtime/Mariliz.Infrastructure/Iac/OfficialReleaseToolchain.cs`: o padrão de download verificado (pasta de dados, manifesto,
  redirecionamento restrito, gravação atômica).
- `runtime/Mariliz.Application/Engineering/KnowledgeRefreshService.cs`: atualização em segundo plano, orçamento e espera.
- ADR-0001 (D3, vetor só com ganho medido) e ADR-0008 (local primeiro, sem telemetria).
