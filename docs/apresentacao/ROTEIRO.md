# Spock Studio: roteiro da apresentação para stakeholders

Texto de cada slide e as notas do apresentador, gerados a partir de [slides-stakeholders/](slides-stakeholders/). Os campos entre colchetes ([metas a definir], [nome e contato de quem apresenta]) são para preencher antes de apresentar.

## 1. cover

- Dê memória, regras e confiança à IA da sua engenharia
- A camada de contexto e governança que funciona sob qualquer IDE e qualquer modelo de IA.
- Roda no seu computador
- Qualquer IDE
- Qualquer modelo

**Notas do apresentador.** Abertura. A mensagem em uma frase: o Spock não é mais um copiloto; é a camada que dá memória (contexto do projeto), regras (padrão e governança) e confiança (revisão, aprovação, reversão) à IA que a equipe já usa. Roda no computador de cada pessoa, sem servidor do fornecedor. Peça aos presentes que pensem em como a IA é usada hoje na empresa deles.

## 2. problem

- O PROBLEMA
- A IA entrou. O controle, ainda não.
- Cada pessoa configura do seu jeito
- Regras, prompts e agentes espalhados, sem padrão nem versão.
- O agente adivinha
- Sem conhecer o projeto, a IA preenche as lacunas com palpite.
- Ninguém sabe se o código é bom
- O que a IA entregou segue para o PR sem uma revisão com critério.
- Mandar o código para fora preocupa
- Cada serviço novo é uma decisão de segurança e de compliance.

**Notas do apresentador.** A dor, em quatro frases. Pergunte à plateia qual delas já aconteceu. 1) Padrão: cada pessoa monta o próprio agente, com as próprias regras. 2) Contexto: sem conhecer o projeto, a IA inventa. 3) Qualidade: o código gerado por IA vai para o PR sem revisão com critério. 4) Segurança: mais uma ferramenta que quer ler o código. O Spock responde às quatro, e a próxima parte mostra como.

## 3. thesis

- A IDEIA
- Uma camada sob qualquer IDE e modelo
- SUA EQUIPE USA
- Claude Code
- Cursor
- Codex
- E OS MODELOS
- OpenAI, Anthropic e Google
- MCP
- Contexto
- O projeto, com origem e frescor
- Harness
- Regras e agentes por stack
- Qualidade
- Revisão com critério
- Gestão
- Números verificados
- LÊ
- SEU PROJETO
- Código e arquitetura
- Decisões e histórico
- Itens e pull requests
- Nuvem e infraestrutura
- Amplifica o que a equipe já usa. Não é mais um copiloto.

**Notas do apresentador.** A tese. O Spock não substitui Claude Code, Cursor ou Codex, nem escolhe o modelo por você. Ele fica por baixo: lê o projeto e entrega o contexto certo à IDE por MCP (o protocolo que essas ferramentas já falam), e governa o que é gravado. Como o Spock não depende de uma IDE nem de um modelo, a empresa não fica presa a nenhum fornecedor.

## 4. principle

- O PRINCÍPIO
- A IA propõe.
- O motor decide.
- A pessoa aprova.
- O modelo nunca escreve no projeto sem plano, aprovação e reversão.

**Notas do apresentador.** O ponto central do produto, dito devagar. A IA propõe: gera planos, achados, sugestões. O motor decide: regras escritas e conferíveis, não o humor do modelo. A pessoa aprova o plano exato antes de qualquer escrita. É isso que permite usar IA em um projeto de verdade sem perder o controle.

## 5. safe-change

- CONTROLE DE VERDADE
- Toda mudança tem plano, diff e volta
- 1
- Plano com diff
- A IA propõe o que mudar, com a diferença exata.
- 2
- Aprovação
- A pessoa lê e aprova o plano exato.
- 3
- Aplicação
- Só o aprovado é gravado, só no escopo permitido.
- 4
- Diário
- Cada operação fica registrada e pode ser reaberta.
- 5
- Reversão
- O que foi aplicado pode ser desfeito.
- Nunca afirma sucesso que não observou. Sem dado, a tela diz “sem dado”.

**Notas do apresentador.** Como o princípio vira rotina. Qualquer escrita no projeto passa por plano com diff, aprovação, aplicação restrita ao escopo permitido, diário e reversão. O valor para a empresa: auditoria e confiança. E uma regra de honestidade do produto: ele não diz que deu certo o que não observou; se não há dado, mostra “sem dado”.

## 6. harness

- PILAR 1 · HARNESS
- Padronize a IA em todos os projetos
- A empresa define como a IA trabalha em cada stack, e o Spock grava isso no projeto, sem copiar arquivo à mão.
- Regras, skills, agentes e hooks por stack
- Plano com diff, aprovação e reversão antes de gravar
- Funciona em Claude Code, Cursor e Codex
- O QUE O HARNESS GRAVA
- Regras do projeto
- Skills por stack
- Agentes
- Hooks
- Servidor MCP do Spock
- Arquivo de estado (lock)

**Notas do apresentador.** O Harness é o conjunto de regras, skills, agentes e hooks que o Spock grava no projeto, por stack, para Claude Code, Cursor e Codex. O ganho para a empresa é padrão sem trabalho manual: uma equipe de plataforma define, e todos os projetos recebem, com plano, diff, aprovação e reversão. Detalhe honesto: quem executa os agentes é a IDE de cada pessoa; o Spock prepara o ambiente e revisa o que sobra no projeto.

## 7. context

- PILAR 2 · CONTEXTO
- O agente deixa de adivinhar
- Projeto
- Arquivos, símbolos e as relações entre módulos e testes
- Decisões
- O porquê de cada escolha, registrado e consultável
- Conhecimento aprovado
- A IDE propõe; uma pessoa decide o que vale
- Histórico
- Commits, itens e pull requests do projeto
- CADA ITEM CHEGA COM
- Origem
- Classificação
- Frescor
- Orçamento de tamanho
- Um índice por projeto, no seu computador, atualizado sozinho e entregue por MCP.

**Notas do apresentador.** O que faz o agente parar de inventar: ele recebe contexto estruturado do próprio projeto. Arquivos e símbolos, relações entre módulos e testes, decisões registradas, conhecimento aprovado por uma pessoa (a IDE só propõe, quem decide é a pessoa), histórico de commits, itens e PRs. Cada item vem com origem, classificação, frescor e dentro de um orçamento de tamanho, para não estourar o contexto do modelo. A busca é lexical (palavra, símbolo e relação); testamos busca vetorial e decidimos não adotar porque o ganho não pagava o custo.

## 8. quality

- PILAR 3 · QUALIDADE
- Revisão com critério, sem achismo
- Juiz | A pergunta que ele responde
- Segurança | Há credencial, arquivo secreto ou certificado desligado?
- Arquitetura | A mudança fere camadas ou fronteiras entre módulos?
- Qualidade | Há conflito de merge ou falha engolida?
- Regressão | Algum teste foi apagado ou desligado?
- O MODELO SÓ PROPÕE
- Cada achado cita arquivo, linha e trecho reais do diff.
- O que não bate com o diff é descartado.
- Falha vira “não rodou”, nunca aprovação.

**Notas do apresentador.** A revisão olha o diff que o agente deixou no git, qualquer que seja o agente. Juízes determinísticos aplicam critérios escritos e conferíveis (segurança, arquitetura, qualidade, regressão); um achado grave e confirmado bloqueia. A revisão por modelo é opcional e só gera hipóteses: o motor confere arquivo, linha e trecho e descarta o que não existe no diff. Se algo falha ou não roda, aparece como “não rodou”, nunca como aprovação. Também confere os critérios de aceite do item, cada um com uma linha do diff como evidência.

## 9. platform

- PILAR 4 · ENGENHARIA
- Do legado à nuvem, passo a passo
- Arquitetura
- Análise de .NET e React que não depende de modelo: camadas, fronteiras e dependências.
- Modernização
- Plano por passos, cada um aprovado por uma pessoa, com saltos de versão de LTS a LTS.
- Infraestrutura
- AWS, Azure e GCP em leitura. IaC com OpenTofu ou Terraform só aplica o plano aprovado.
- A IA ajuda a desenhar. Quem libera cada passo é uma pessoa.

**Notas do apresentador.** Três frentes com a mesma regra de aprovação. Arquitetura: análise determinística do projeto existente. Modernização: plano por passos aprovados, com saltos de versão de LTS a LTS. Infraestrutura: leitura das nuvens (AWS, Azure, GCP) e IaC com OpenTofu/Terraform em que a escrita só acontece pelo apply de um plano aprovado, com estado, drift e custo (custo hoje na AWS). Não prometa execução autônoma: não existe.

## 10. management

- PILAR 5 · GESTÃO
- Números que a IA não pode inventar
- Fluxo
- Indicadores de entrega e riscos do projeto.
- Previsão
- Simulação de Monte Carlo para estimar prazos.
- Relatórios
- Linha do tempo e relatórios gerenciais prontos.
- Toda resposta separa fato, cálculo, inferência e recomendação, e mostra a evidência.
- Um verificador confere o que o assistente afirma antes de mostrar.
- Spock Studio: lê Jira e GitHub, só leitura

**Notas do apresentador.** Gestão calculada a partir de Jira e GitHub, em leitura: indicadores de fluxo, riscos, previsão por Monte Carlo, relatório e linha do tempo. O diferencial é a honestidade: o assistente passa por um verificador de resposta, e uma resposta de IA distingue fato, cálculo, inferência e recomendação, com evidência. O Spock não publica nada em cartão nem em PR.

## 11. trust

- CONFIANÇA
- Seu código fica no seu computador
- O que nunca sai
- Código-fonte e arquivos
- Pedidos e nomes de projeto
- Chaves e senhas, guardadas no cofre do sistema
- O que você controla
- Uma versão sem nenhum destino de dados, para quem proíbe qualquer saída
- Auditoria e reversão de cada mudança
- O provedor de IA, escolhido por você
- Trechos que você pede à IA para analisar vão ao provedor que escolheu, sob as regras dele. Não há servidor nem login do Spock.

**Notas do apresentador.** A resposta para a pergunta de segurança. O Spock roda no computador de cada pessoa; o fornecedor não recebe código, arquivos, pedidos nem nomes de projeto. A única coisa que volta é um relatório de erro do próprio aplicativo, sem identificar organização, projeto ou pessoa, que pode ser desligado, e há uma versão montada sem nenhum destino. Seja transparente: o que a pessoa manda a um modelo de IA vai ao provedor que ela configurou, e valem as regras dele. As chaves ficam no cofre do sistema operacional. Detalhes em docs/transparencia-de-dados.md.

## 12. freedom

- LIBERDADE
- Seu modelo, sua IDE, sua escolha
- MODELOS
- OpenAI
- Anthropic
- Google
- IDES E AGENTES
- Claude Code
- Cursor
- Codex
- COMO CHAMAR O MODELO
- Com uma chave de API
- Com o Claude Code CLI e a sua assinatura
- Pelo agente da sua própria sessão
- Trocar de modelo não faz o Spock esquecer o projeto: o índice não depende do modelo.

**Notas do apresentador.** Independência de fornecedor. Três provedores de modelo (OpenAI, Anthropic e Google) e três ambientes de IDE (Claude Code, Cursor, Codex). Três modos de chamar o modelo, descritos no README do produto: chave de API, o Claude Code CLI com a assinatura da pessoa, ou o próprio agente da sessão. O que o Spock sabe do projeto vive no índice local, que não depende de modelo; trocar de modelo não perde o conhecimento. Se perguntarem qual modo está mais maduro: o modo com chave e o modo sessão (via MCP) são os mais usados nos testes; confirme o estado do modo CLI antes de prometê-lo.

## 13. roles

- PARA QUEM
- Quem ganha com o Spock
- Quem | O que ganha
- Plataforma e arquitetura | Padrão de IA por stack, versionado e reversível
- Tech leads | Revisão com critério do que o agente entregou
- Gestão de engenharia | Indicadores e riscos sem montar planilha
- DevOps | IaC com aprovação do plano e auditoria
- Segurança e compliance | Dados no computador, cofre, auditoria e política por IDE

**Notas do apresentador.** Cada papel tem uma dor diferente e o Spock responde a cada uma. Se a plateia for de uma área só, passe pelas linhas dela com um exemplo concreto e deixe as outras como visão de conjunto.

## 14. roadmap

- ONDE ESTAMOS
- Pronto hoje e o que vem a seguir
- Construído e testado
- Harness com plano e reversão
- Contexto por MCP e Project Brain
- Revisão com juízes e critérios
- IaC com aprovação do plano
- Gestão calculada, em leitura
- Em validação com uso real
- Rodadas com IDE, projeto e modelo reais
- Instaladores e todos os conectores
- Próximos passos
- Organização e multiusuário
- Conformidade do trabalho dos agentes com o Harness
- Avaliações contínuas
- Decidimos por medição: testamos busca vetorial e a adiamos, porque o ganho não pagava o custo.

**Notas do apresentador.** Honestidade constrói confiança. Construído e testado: Harness, contexto, revisão, IaC e gestão em leitura. Em validação: várias rodadas ainda precisam de IDE, projeto e modelo reais; nem todos os conectores nem os instaladores foram validados com credenciais reais. Próximos: camada de organização e multiusuário (hoje cada pessoa tem o seu Spock) e a conformidade do trabalho dos agentes com o Harness, que está desenhada e adiada. O exemplo da busca vetorial mostra a disciplina do time: medimos em 62 perguntas e decidimos não construir por ganho pequeno e custo grande.

## 15. closing

- PRÓXIMO PASSO
- Vamos testar em um projeto real
- 1
- Escolher um projeto e uma equipe piloto
- 2
- Definir juntos o que medir [metas a definir]
- 3
- Rodar com a sua IDE e o seu modelo e revisar os resultados
- [nome e contato de quem apresenta]

**Notas do apresentador.** Fechamento com um convite concreto: um piloto curto em um projeto real, com a IDE e o modelo da própria equipe. Substitua os campos entre colchetes: as metas do piloto (por exemplo, tempo de revisão, retrabalho, aderência ao padrão) e o contato. Não prometa números que ainda não foram medidos.

