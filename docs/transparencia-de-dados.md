# Transparência de dados do Spock Studio

Para quem avalia, contrata ou administra o Spock Studio numa organização. Descreve o que o aplicativo faz com os dados, não é
parecer jurídico: a base legal e as cláusulas ficam no contrato e na política de privacidade do fornecedor.

## Em resumo

- O Spock Studio roda no computador de cada pessoa. Não há servidor do fornecedor nem login. **O fornecedor não recebe o
  código-fonte, os arquivos, os pedidos nem os nomes dos projetos.**
- A única coisa que volta ao fornecedor é um **relatório de erro do próprio aplicativo**, quando ele quebra, para o defeito ser
  corrigido. Vem ligado por padrão, mostra o que envia e desliga com um clique.
- A organização pode montar uma versão **sem destino**: nada é enviado, em nenhuma circunstância.

## O que o relatório é, e o que ele não é

O relatório conta uma falha **do Spock Studio** (o aplicativo, o host ou o motor quebrando). Não relata bugs do código da
organização, e **não diz qual organização, qual projeto nem qual pessoa o enviou**. Com ele o fornecedor sabe que a versão X
quebra no sistema Y, não que quebrou na empresa Z.

## O que é enviado

| Camada | O que sai |
| --- | --- |
| Interface | O tipo e a mensagem do erro, limpa, e o rastro de onde ele aconteceu no código do aplicativo |
| Host | O mesmo que a interface |
| Motor | **Só** o tipo do erro e o rastro. A mensagem não é enviada, porque ali ela é texto livre que pode vir de arquivos e nomes do projeto |

Em todo relatório vão também a versão do Spock Studio, a camada (`ui`, `host` ou `motor`), se é uma versão de desenvolvimento ou
de distribuição, e o sistema operacional e o ambiente de execução.

Só erros. Não há rastreamento de desempenho, gravação de tela ou de sessão, nem registro de cliques, navegação, rede ou console.

**Localização aproximada.** O serviço que recebe os relatórios pode registrar o país, a região e a cidade, que ele deduz da
conexão de quem enviou. O aplicativo não envia essa informação, e o endereço de rede não fica guardado. A localização é aproximada
e não identifica sozinha uma pessoa nem uma organização, mas é um dado que existe.

## O que nunca sai

- Código-fonte, conteúdo de arquivos, texto dos pedidos e nome de projeto.
- Chaves, senhas e tokens: o que parece segredo vira um marcador antes de sair do computador.
- Caminhos de pasta e e-mails, também trocados por marcadores.
- Nome da pessoa, nome do computador, requisição e dados extras: são removidos do relatório.

A limpeza roda **no computador, antes de sair**, numa regra única e testada. No motor, se a limpeza falhar, o relatório é
descartado em vez de enviado sujo. O comportamento está no código aberto (`desktop/ui/src/features/error-reporting`,
`desktop/host/src-tauri/src/error_reporting`, `runtime/Mariliz.Core/Reporting`) e na
[ADR-0012](architecture/adr/0012-envio-de-relatorios-de-erro.md).

## E o código do projeto, para onde vai?

Para lugar nenhum fora do computador, com uma exceção que a própria organização controla: o **provedor de IA e as integrações
que ela conecta com as suas credenciais** (modelo de IA, repositório, gerenciador de tarefas, nuvem). Trechos do projeto que a
pessoa pede para a IA analisar podem ir ao provedor de IA escolhido, e valem as regras desse provedor, não as do fornecedor do
Spock Studio. As chaves ficam no cofre do sistema operacional do computador.

### Jira: entrar com a conta Atlassian

É uma das formas de conectar o Jira Cloud, ao lado do token. Quem escolhe **Entrar com a conta Atlassian** autoriza o Spock Studio
na página da própria Atlassian, aberta no navegador do sistema. O que acontece com os dados:

- **Para onde o aplicativo fala:** `auth.atlassian.com` (login, renovação e revogação) e `mcp.atlassian.com` (leitura dos itens).
  Nenhum endereço do fornecedor do Spock Studio entra nesse caminho.
- **Cadastro na Atlassian:** na primeira vez, o aplicativo registra nela um cliente público deste computador (sem segredo
  embutido no código). A Atlassian passa a listar o acesso nos aplicativos conectados da conta, onde ele também pode ser revogado.
- **Permissão:** só de leitura (`read:jira-agent-interface`, `search:jira-agent-interface`, `read:me`) e `offline_access`, para
  renovar o acesso sem pedir o login de novo. O Spock Studio não escreve no Jira.
- **O que fica no computador:** a autorização (acesso e renovação) fica no cofre do sistema, nunca em arquivo comum, na trilha ou
  em relatório de erro. Os itens lidos dos projetos vinculados são gravados na pasta de dados do aplicativo, como nas outras
  integrações. **Desconectar** e **Remover** revogam a autorização na Atlassian e a apagam do computador; se a Atlassian estiver
  fora do ar, ela é apagada do computador do mesmo jeito e a trilha registra que a revogação não foi confirmada.
- **Limite:** o prazo (data de vencimento) dos itens não chega por este acesso, e a data de conclusão é aproximada.

### Revisão de código com modelo: conformidade com as regras do projeto

Quando a pessoa marca, à parte, **"Conferir se a alteração seguiu as regras do Harness"** (opção `checkConformance`), o Spock Studio faz
uma pergunta ao provedor de IA: a alteração segue as regras que o projeto tem? É uma chamada a mais, escolhida separadamente da
**revisão por modelo** (`useModel`): marcar uma não liga a outra. Além do trecho alterado, vai o **texto** destas regras:

- as regras e skills que o Spock Studio gravou no projeto ao aplicar o Harness (`.claude/`, `.cursor/` e equivalentes) e que a
  pessoa não editou; e as regras aprovadas pela proposta do Harness Engineer;
- as regras de qualidade (`QR-*`) que o projeto listou em `rules:` no `spock.yaml`, com o modo e a gravidade escolhidos.

Só vão as regras cujo escopo (`paths:`) casa com os arquivos alterados. O que a pessoa editou à mão nos arquivos do Harness **não
vai**: fica de fora e o relatório diz qual ficou. Cada regra é cortada em 6.000 caracteres e o conjunto em 24.000. Linhas com
cara de segredo viram marcador antes de sair do computador, como no trecho alterado.

Não sai nada disso na **revisão simples** (a que o Boot e as ferramentas MCP chamam), que não usa modelo, nem na revisão por
modelo sozinha. Sem a opção de conformidade marcada, nenhuma pergunta de conformidade é feita, e o Spock Studio não envia conversa, prompt nem resultado do agente. O fornecedor do
Spock Studio continua sem receber nada: o destino é o provedor que a organização conectou, com as regras dele.

## Como a organização controla

1. **Desligar numa máquina:** Configurações › Diagnóstico › Envio de erros. Ao desligar, a interface e o host param na hora; o
   motor, na próxima abertura. A escolha vale só naquele computador.
2. **Versão sem destino:** o destino é uma configuração de montagem, não de código. Uma versão montada sem ele diz na tela
   que nada é enviado e mantém o interruptor desligado. É o caminho para organizações que proíbem qualquer saída de dados.
3. **Bloqueio de rede:** o endereço de envio pode ser bloqueado no firewall. Uma falha ao enviar é ignorada, e o aplicativo
   continua funcionando.
4. **A escolha tem de durar:** se o computador não consegue guardar a preferência, o envio não liga.
5. **Aviso:** na primeira abertura, a tela inicial avisa uma vez o que é enviado e como desligar.

## Retenção, acesso e localização do tratamento

- **Quem acessa:** o fornecedor do Spock Studio, no projeto de monitoramento onde os relatórios chegam.
- **Por quanto tempo:** a retenção segue a configuração do serviço de monitoramento. Este repositório não a define.
- **Onde:** o serviço de monitoramento contratado pelo fornecedor processa os relatórios em servidores nos Estados Unidos.
- **Operadores e cláusulas:** a relação dos serviços que tratam os relatórios e o papel de cada parte constam do contrato.

## Como conferir

- A tela **Configurações › Diagnóstico › Envio de erros** lista o que é enviado e o que nunca é.
- O código e os testes da limpeza são abertos, e a ADR-0012 registra as decisões e os limites.
- Para uma auditoria independente, rode uma versão sem destino e confirme, com o monitor de rede da sua organização, que o
  aplicativo não abre conexão para o envio de relatórios.
