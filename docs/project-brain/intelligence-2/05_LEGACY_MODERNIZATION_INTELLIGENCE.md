# 5. Legacy Modernization Intelligence

> Data: 2026-12-19. Proposta; nada implementado. Convenções no [README](README.md). Depende do modelo do
> [documento 4](04_KNOWLEDGE_GRAPH_SPEC.md).
>
> Ajuste de 2026-12-24 (entrega 5.8 do [documento 9](09_IMPLEMENTATION_ROADMAP.md)): as seções 5.2 e 6 passaram a tratar a validação como
> qualificador do estado, e não como um estado à parte. O que mudou e o porquê estão na seção 6.

## 1. Ponto de partida **[F]**

O que existe hoje de modernização é o `ModernizationService` (`runtime/Mariliz.Application/Analysis/ModernizationService.cs`) e a política de versões
(`VersionPolicy`): um **plano de passos por versão**, que usa o relatório de arquitetura (`ModernizationService.cs:56`). Não há
mapa funcional do legado, nem do destino, nem comparação entre os dois (documento 1, seção 9).

A proposta muda o eixo: em vez de "de qual versão para qual", **"o que o sistema faz e o que o sistema novo já faz"**.

## 2. Princípio: paridade por evidência, planejamento global, execução por checkpoints

Migrar direto para o destino **não** elimina etapas de compatibilidade; elimina a obrigação de passar por **cada versão
intermediária**. O plano tem duas partes:

- **Planejamento global**: o Spock lê o legado inteiro, escolhe e justifica o destino, e monta o mapa de capacidades a reproduzir.
- **Execução por fatias com portões**: cada fatia (capacidade) tem critérios de aceite, testes e checkpoints. Etapa intermediária
  só existe quando **há uma razão técnica registrada** (por exemplo, migração de dados que exige uma versão de transição, ou uma
  mudança de quebra que o destino não oferece como compatível).

## 3. Análise do sistema legado (engenharia reversa)

Produz o **mapa de capacidades do legado**, em camadas, cada item com evidência (documento 4):

1. **Pontos de entrada**: rotas e controladores, jobs agendados, consumidores de fila, comandos, telas, procedimentos expostos.
   São o ancoradouro mais confiável de "funcionalidade", porque são o contrato com o mundo externo.
2. **Fecho de execução** de cada ponto de entrada: travessia de `calls` (resolvidas e inferidas, com as ambíguas listadas) até as
   bordas: tabelas lidas e escritas, serviços externos, filas, arquivos.
3. **Regras de negócio candidatas**: condições, validações e cálculos dentro do fecho (comparações, limites, ramos), extraídos
   como **candidato** com a posição no código. Quem **declara** a regra é a pessoa, no Registro (tipo `business-rule`, que existe).
4. **Contratos**: assinatura e esquema de entrada e saída, códigos de retorno, eventos publicados, colunas escritas.
5. **Comportamentos implícitos**: efeitos colaterais não declarados (escreve em tabela não citada, dispara e-mail, depende de
   configuração, de horário ou de ordem de execução), listados como **achados**, não como regra.
6. **Padrões antigos e dívida**: uso de APIs obsoletas, acoplamento, ciclos, ausência de teste (camada de qualidade).
7. **Documentação x código**: documento que cita arquivo, rota ou regra inexistente (afirmação `declared` contra o grafo
   `broken`); rota existente e sem documentação (`entry_point` sem âncora de documento).

Resultado: uma **capacidade** (`capability`) = ponto de entrada + fecho + dados tocados + integrações + testes que a exercitam +
regras aprovadas. Capacidade é o nó que se compara, **não** a classe nem o arquivo.

## 4. Análise do sistema de destino e escolha do alvo

Hoje o Spock tem política de versões e dados de ciclo de vida. A proposta acrescenta um **registro de decisão do destino** (decisão
imutável, como as demais) com:

- versão candidata, suporte e fim de suporte, mudanças de quebra relevantes **para este projeto** (cruzando o que o legado usa, do
  grafo, com a lista de mudanças de quebra), dependências do legado que não existem no destino, requisitos de infraestrutura;
- restrições operacionais (banco, hospedagem, pipeline);
- alternativas descartadas e o porquê.

A versão mais recente **não** é presumida: a justificativa e a validação (compilação de uma fatia mínima, execução dos testes de
caracterização, auditoria de licenças) fazem parte do critério de aceite do alvo.

O sistema de destino, quando já existe parcialmente, passa pela **mesma extração**, gerando seu próprio mapa de capacidades.

## 5. Comparação de paridade

### 5.1 O espaço de comparação

Dois projetos (ou duas revisões) têm cada um o seu grafo. A comparação é uma **terceira camada** (`parity`), com nós de
correspondência e arestas `equivalent_to` que **não** vivem em nenhum dos dois grafos e que carregam evidências próprias. Assim,
apagar ou refazer a comparação nunca altera o conhecimento de nenhum dos sistemas.

### 5.2 Como se casa legado e moderno (sem confiar em nome)

O casamento é um **conjunto de evidências**, na ordem de força:

| Evidência | Como se obtém | Peso para afirmar paridade |
| --- | --- | --- |
| **Comportamento observado** | cenários de caixa-preta executados no legado **e** no moderno, com os mesmos passos (DD-PBI-16 e entrega 5.11: o teste do legado não roda no moderno quando a tecnologia muda); o resultado vem da execução, nunca de quem escreveu o cenário | **prova**: única que dá a validação "validado" a um estado |
| **Contrato equivalente** | rota, verbo, esquema de entrada e saída, nome de evento, tabela e colunas, endpoint externo chamado | forte: sustenta "implementado" sem validar o comportamento |
| **Dados tocados** | mesmo conjunto de tabelas e colunas lidas e escritas, mesmas filas e serviços | média |
| **Estrutura do fecho** | impressão digital do fecho (tipos de operação, bordas, ramos) normalizada | média; gera candidatos |
| **Semântica textual** | nomes, comentários e documentos comparados por similaridade (lexical, glossário, modelo) | **só gera candidato**, nunca confirma |
| **Declaração humana** | pessoa afirma "X substituído por Y" | `approved`, com autor e data |

Regras duras:

1. **Nome parecido nunca basta.** Similaridade textual abre um candidato e pede evidência de contrato ou de comportamento.
2. **O modelo de linguagem propõe correspondência e explica; a evidência decide.** O candidato do modelo não pontua como prova.
3. **Cada correspondência guarda as evidências que a sustentam e as que a contradizem**, e a **menor classe** entre as usadas
   (como o "elo mais fraco" do caminho).
4. Sem teste de caracterização, o melhor resultado possível é o estado "implementado" com a validação "não validado" (seção 6): o
   relatório diz isso e **recomenda gerar o teste** (esta é uma tarefa que o Spock já sabe orquestrar).

Exemplo do pedido:

| Legado | Moderno | Evidências aceitas | Estado |
| --- | --- | --- | --- |
| módulo de autenticação (`Login`, `Sessao`) | `AuthenticationService` + provedor de identidade | rota de login e esquema de token comparados; fluxo de falha reexecutado; **sem** teste de expiração de sessão | **implementado**, validado no fluxo observado; a expiração de sessão não tem cenário e isso fica dito |
| regras de autorização (`if` por perfil em 14 pontos) | políticas de autorização | candidato por estrutura do fecho; regras do legado listadas como candidatas à aprovação | **regra de negócio não identificada** até alguém aprovar o conjunto |
| persistência de usuários (tabela `Usuarios`) | `UserRepository` | tabela e colunas escritas iguais; coluna `UltimoAcesso` não escrita no moderno | **comportamento diferente** |
| integração com serviço externo X | `ExternalIdentityIntegration` | mesmo endpoint e esquema; tratamento de timeout diferente | **implementado com comportamento diferente** (timeout) |

## 6. Classificação de resultados (GAP Analysis)

Cada capacidade, dependência e regra do legado recebe **um** estado, com a evidência que o sustenta:

| Estado | Critério mínimo de evidência |
| --- | --- |
| **Implementado** | correspondência por contrato, ou correspondência confirmada pela pessoa. Sai sempre com a validação ao lado (abaixo) |
| **Implementado parcialmente** | parte do fecho ou dos contratos sem correspondente (lista exata do que falta). Também sai com a validação |
| **Não implementado** | capacidade do legado sem correspondência nenhuma, nem candidata; ou com todas recusadas pela pessoa |
| **Implementado com comportamento diferente** | correspondência por contrato, divergência observada (teste, dados escritos, tratamento de erro) |
| **Substituído por outra solução arquitetural** | a responsabilidade existe no destino por mecanismo diferente (por exemplo, regra no código virou política do provedor de identidade); exige declaração aprovada. Também sai com a validação |
| **Dependência não migrada** | pacote, serviço externo, tabela ou fila usado pelo legado e ausente no destino |
| **Regra de negócio não identificada** | fecho contém condições sem regra aprovada nem correspondente; ou regra documentada sem implementação achada |
| **Necessita validação humana** | evidência só estrutural ou textual, contrato que aponta um grupo e não um par (classe `ambiguous`), ou evidências em conflito; nunca resolvido por modelo |
| **Não aplicável ao destino** | declarado (aprovado) com motivo; o relatório lista para revisão periódica |

**Validação: um qualificador, não um décimo estado.** Os nove estados dizem **o que existe** no destino; a validação diz **como se
sabe**. Ela vale nos três estados que afirmam que a responsabilidade está no destino (implementado, implementado parcialmente e
substituído por outra solução) e tem dois valores:

| Validação | Critério |
| --- | --- |
| **Validado** | pelo menos um cenário observado verde no legado e no moderno para a correspondência, e nenhum divergente (verde num lado e vermelho no outro). Cenário que não rodou até o fim num dos lados, ou que ficou vermelho nos dois, é "Sem dado": não valida nem reprova |
| **Não validado** | nenhum comportamento observado |

Nos outros seis estados não há validação. "Implementado e validado" é o estado "implementado" com a validação "validado"; o
"implementado, não validado" da seção 5.2 é o mesmo estado com a validação "não validado". Um cenário vermelho não é um valor da
validação: leva ao estado "implementado com comportamento diferente". Não existe "parcialmente validado": nenhuma evidência diz o que
**faltou** observar; o item traz a contagem dos cenários observados e o leitor julga. Um estado à parte ("implementado, não
validado") foi descartado porque deixaria "parcial" e "substituído" sem poder dizer se foram observados, ou obrigaria a multiplicar
estados. **O estado nunca é mostrado sem a validação ao lado**, e toda contagem por estado traz os dois juntos.

O **relatório de GAP** traz, por estado: quantidade (com a validação), lista com evidência, risco (pela criticidade da capacidade,
documento 6) e a ação recomendada. Não traz nota global de "porcentagem migrada" apresentada como verdade; traz a **distribuição por
estado e por classe de evidência**, para que "80% implementado" não esconda que só 10% foi validado.

## 7. Checkpoints técnicos na migração direta **[R]**

Por capacidade, e **antes** de chamá-la de concluída:

1. contrato do moderno compatível com o do legado (diferença de esquema de API, eventos e tabelas);
2. testes de caracterização do legado verdes no moderno;
3. compilação, análise estática, auditoria de licenças e de segurança (as portas que o Spock já tem na revisão e no Harness);
4. paridade de requisitos não funcionais **declarados** (tempo de resposta, volume), medida quando o projeto tem como medir;
5. revisão humana dos estados "diferente" e "necessita validação".

As migrações de dados e as mudanças de quebra que exigem etapa intermediária entram no plano como **degraus justificados**, não
como padrão.

## 8. O que o Spock **não** deve afirmar

- "Equivalente" por nome, estrutura ou texto sem contrato ou comportamento.
- Paridade de regra de negócio que ninguém declarou: o que o extrator vê são **condições**, não intenção.
- Cobertura de linguagens sem extrator, ou de lógica em configuração, procedure de banco ou reflexão (vai em `blindSpots`).
- Percentual único de migração.

## 9. Riscos

- **Capacidade mal delimitada** (ponto de entrada que dispara muito trabalho): a travessia tem teto e relata o que cortou.
- **Teste de caracterização inexistente**: é o gargalo real; sem ele o relatório fica em "implementado, não validado".
- **Falso casamento** (dois módulos com contrato parecido e finalidades diferentes): por isso candidato textual nunca confirma e
  toda correspondência listada tem as evidências contrárias.
- **Esforço**: é a frente de maior complexidade e a de maior diferencial (documento 10); entra na fase 5, depois do impacto e
  do modelo estarem provados.
