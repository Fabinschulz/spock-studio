# QD-1: onde mora o contrato de regras da Q4

> Comparativo para a decisão do dono, escrito em 2026-11-30. Feito por leitura do código e do
> [ADR-0011](../architecture/adr/0011-engineering-quality-intelligence.md); nenhuma das duas opções foi prototipada, e as
> estimativas de esforço são julgamento, não medição. **Decidida em 2026-11-30: o dono aprovou a opção B** (registro no ADR-0011).
> O texto abaixo é o comparativo como foi apresentado.

## A pergunta

A Q4 (governança de regras, [ROADMAP](../ROADMAP.md) seção 8) pede um modelo canônico de regra: identificador, escopo, gravidade, tipo
de validação, modo (informativo, aviso ou bloqueante), exceção com responsável e histórico, e uma hierarquia com precedência
(organização, portfólio, projeto, repositório, diretório, stack, tipo de atividade) em que nenhuma regra local contorna uma
obrigatória. A QD-1 pergunta onde esse contrato mora: **numa camada nova sobre o Harness** ou **num campo estruturado nos arquivos
que o Harness já projeta**.

## O que existe hoje

Há três lugares em que "regra" aparece, e nenhum fala com os outros:

- **Regras `QR-*` do motor** (`Quality/ReviewRules.cs`): regras fixas, cada uma com gravidade, confiança e juiz definidos no código.
  Quem decide é o motor.
- **Regras do Harness**: texto que o Harness projeta nas IDEs (por stack, e as "regras do projeto" que a pessoa cria). Orientam o
  agente; o motor não as verifica linha a linha, e todo relatório de revisão diz isso.
- **O arquivo de declaração do projeto** (`spock.yaml`, ou `mariliz.yaml` num projeto anterior à troca de nome; esquema 1): `project`, `implementationModel`, `aiEnvironment(s)`,
  `components.exclude`, `evals.required` e `knowledge`. É da pessoa: a aplicação só o edita em pontos específicos, com plano aprovado.

## As duas opções

**A. Camada nova sobre o Harness.** O motor teria um repositório próprio de regras, na pasta de dados do Spock. O Harness passaria
a gerar o texto das IDEs a partir dele.

**B. Campo estruturado nos arquivos que o Harness já projeta.** Cada regra ganha metadados estruturados no próprio arquivo de
regra, e o `spock.yaml` ganha uma seção `rules:` para ajustes e exceções. O motor lê isso. O Harness continua sendo a única fonte.

| Critério | A. Camada nova | B. Campo estruturado |
| --- | --- | --- |
| Fonte única | Duas fontes até migrar tudo (regra do Harness e regra da camada) | Uma só |
| Risco declarado no roadmap ("segundo sistema de configuração") | Alto: é exatamente esse risco | Baixo |
| Versionamento | Fora do Git, por máquina, a menos que se construa sincronização | No Git: passa por revisão de PR e viaja com o repositório |
| Camadas de cima (organização, portfólio) | Natural: o repositório de regras já está fora do projeto | Não cabe no repositório: precisa de uma fonte externa só de leitura, que depende da decisão DD-2 |
| Regra obrigatória que o projeto não contorna | Fácil: o projeto nem tem como editar | Precisa de um piso definido pelo motor ou pela organização, porque um arquivo do repositório pode ser editado por qualquer um, inclusive por um agente |
| Exceção com responsável, validade e histórico | Guardada na pasta de dados; a equipe não a vê no PR | Fica no repositório, mas só vale com plano aprovado, responsável e prazo, e aparece no relatório |
| Encaixe com o que já existe | Exige migrar o Harness, o editor de declaração e o catálogo | Reaproveita o editor de declaração e as regras do projeto; as `QR-*` viram o primeiro conjunto |
| Esforço (julgamento) | Maior: repositório, tela, geração das regras das IDEs, migração | Menor por etapa: modelo e leitor, depois exceções, depois tela |

## Recomendação

**B primeiro, desenhado para receber a camada de organização depois.**

- É a única das duas que cumpre o aceite da Q4 sem criar um segundo sistema de configuração, e combina com o princípio que já vale
  hoje: a declaração é da pessoa e vive no Git.
- O ponto fraco do B se trata com dois cuidados:
  1. O motor define um **piso**: regras obrigatórias que o arquivo do projeto pode endurecer, mas nunca afrouxar.
  2. Exceção só vale com **responsável, prazo e plano aprovado**, e sempre aparece no relatório da revisão. Nada que um agente
     escreva sozinho num arquivo vira exceção.
- A camada de organização entra depois como uma fonte externa de leitura (decisão DD-2), mesclada com precedência. O desenho do B
  deixa o encaixe pronto.

O que o B **não** resolve sozinho é a camada de organização e portfólio. Se ela for necessária já, o A (ou um híbrido) volta a valer.

## O que o dono precisa responder

1. A camada de organização e portfólio é necessária agora, ou pode esperar a DD-2?
2. Um agente pode **propor** uma exceção, desde que só uma pessoa a aprove? Ou nenhum arquivo de exceção pode nascer de agente?
3. O piso (as regras obrigatórias) começa só com as `QR-*` críticas, como credencial de provedor e arquivo que guarda segredo?

## Primeira entrega, se for o B

Pequena e sem mudar comportamento: o modelo canônico de regra, o leitor da seção `rules:` do `spock.yaml` e as `QR-*` atuais
mapeadas para o modelo. Exceções e a tela vêm em entregas seguintes, cada uma em seu PR.
