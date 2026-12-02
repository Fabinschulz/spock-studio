# ADR-0012 — Envio de relatórios de erro, ligado por padrão e desligável

**Status:** aceita em 2026-12-01 pelo dono. Revisada no mesmo dia: a primeira versão pedia o envio desligado por padrão, e o
dono decidiu que ele vem **ligado**.
**Substitui em parte:** a frase "sem telemetria" da [ADR-0008](0008-modelo-de-distribuicao.md). O resto da ADR-0008
(local-first, sem servidor, sem login) continua valendo.

## Contexto

O Spock Studio roda no computador de cada pessoa. Quando algo quebra, o dono do produto só fica sabendo se a pessoa copiar o
relatório do Diagnóstico e o enviar. Sem isso não há como saber quais erros acontecem em campo, em que versão, nem quantas
pessoas atingem. O produto prometia que nada sai do computador sem a pessoa decidir, e o `ROADMAP` já previa uma "telemetria
mínima" (C-2) ainda não feita.

## Decisão

1. **Ligado por padrão, e a pessoa desliga quando quiser.** Em Configurações › Diagnóstico ela vê o que é enviado e desliga. Na
   primeira abertura a Home mostra um aviso, uma vez, dizendo o que é enviado e como desligar. Desligado, nenhum pacote do serviço
   de monitoramento é carregado e nenhuma conexão é aberta.
2. **A escolha tem de durar.** Se o computador não consegue guardar a preferência (armazenamento bloqueado ou cheio), o envio **não
   liga**: um "desligar" que não dura seria uma promessa falsa, porque o envio voltaria na abertura seguinte.
3. **Só erros.** Sem rastreamento de desempenho, sem gravação de sessão, sem migalhas de pão (cliques, navegação, rede, console),
   sem identificação de pessoa.
4. **A limpeza acontece antes de sair do computador**, numa regra pura e testada (`features/error-reporting/domain/scrub.ts`),
   com o mesmo critério do registro do host: segredos, caminhos de pasta e e-mails viram marcadores; `request` (exceto o
   identificador do navegador), `user`, nome da máquina, contextos além de sistema e navegador, e dados extras são removidos.
   Nome de projeto, texto de pedido e conteúdo de arquivo nunca entram no relatório.
5. **O destino é uma configuração de build**, não de código: `VITE_SENTRY_DSN`, vazio por padrão. Sem ele a interface diz que
   esta versão não tem para onde enviar, o interruptor fica desligado e nada é enviado, mesmo com o padrão ligado. O endereço
   não é versionado: entra pelo CI no build de distribuição, e o repositório público não cita a conta nem o projeto.
6. **Uma fatia por camada.** Esta ADR cobre a interface (React). O host (Rust) e o motor (.NET) entram em mudanças próprias, com
   a mesma regra de padrão ligado, de aviso e de limpeza, e marcam cada evento com a camada (`ui`, `host`, `motor`).

   **O motor (.NET)** usa o SDK `Sentry` (MIT) em `Mariliz.Infrastructure/Reporting`, atrás da porta `IErrorReporter`
   (`Mariliz.Application/Reporting`), com a etiqueta `component=motor` e o `release` e o `environment` em todo evento. A
   configuração é a mínima: só erros, sem desempenho, migalhas, sessões, relatórios de cliente nem anexos. O que entra no relatório:
   falhas não tratadas do processo (`AppDomain.UnhandledException` e `TaskScheduler.UnobservedTaskException`) e as falhas
   inesperadas que viram `INTERNAL_ERROR` ao responder um pedido. Erros de negócio (`EngineException` com código, como
   `MODEL_AUTH_FAILED`, `CLOUD_*` e `INTEGRATION_*`), parâmetro inválido, cancelamento, prazo e falha de rede não são relatados
   (`UnexpectedFailures`). A limpeza (`ReportScrubber`, em `Mariliz.Core`) é a mesma da interface, com os mesmos marcadores
   (`[segredo]`, `[caminho]`, `[email]`) e reaproveitando o `SecretScanner`; o evento enviado é montado do zero só com o tipo e a
   pilha limpos, sistema e runtime, de modo que usuário, nome da máquina, requisição, migalhas, dados extras, módulos e
   variáveis locais nunca saem. Se a limpeza falhar, o evento é descartado.

   **A mensagem da exceção do motor não é enviada** (decisão do dono, 2026-12-01). No motor ela é texto livre, vindo de arquivos,
   chaves e nomes do projeto, e nenhuma regra de limpeza garante que um nome de projeto não esteja nela, o que esta ADR promete que
   nunca sai. O tipo e a pilha bastam para localizar o defeito. Na interface e no host a mensagem segue, limpa por regra, porque lá
   ela quase sempre descreve código e não dados do projeto.

   O contrato com o host são três variáveis de ambiente, lidas uma vez na subida do processo: o motor só inicia o SDK quando
   `SPOCK_ERROR_REPORTING` é exatamente `on` **e** `SPOCK_SENTRY_DSN` não está vazio; `SPOCK_RELEASE` traz a versão (sem ela, vale a do
   motor). Em qualquer outra situação o SDK não é iniciado, nenhuma conexão é aberta e o motor funciona igual. O destino não é
   compilado nem versionado. Falha ao iniciar ou ao enviar é engolida, e ao encerrar a fila é esvaziada em até 2 s.
7. **O SDK entra por carregamento sob demanda**, atrás de uma porta (`ReportingPort`): o domínio e a interface não importam o SDK,
   e trocar de serviço não muda a regra de privacidade.

## Consequências

- A CSP do host passa a permitir `connect-src` ao domínio de envio do serviço.
- Nova dependência (`@sentry/react`, MIT) no inventário de licenças e no SBOM.
- A escolha vale só neste computador (preferência local) e vale também para as próximas aberturas.
- **O produto passa a enviar dados sem a pessoa ter pedido.** O que reduz o risco: o envio é só de erros, tudo passa pela limpeza,
  a pessoa é avisada uma vez e desliga com um clique. O que fica a cargo do dono: a política de privacidade do produto precisa
  dizer isso, e organizações que proíbem qualquer saída de dados vão precisar de um build sem destino (basta não definir
  `VITE_SENTRY_DSN`) ou da opção desligada. A base legal do tratamento (por exemplo, a LGPD) é decisão do dono.
- Quem recebe os relatórios passa a ter dados de usuários: o acesso ao projeto do serviço é do dono do produto, e a retenção
  segue a configuração do serviço.
- **Localização aproximada (conferido em 2026-12-02).** Um evento real do host, lido pela API do serviço, não trazia endereço de
  rede, usuário nem requisição, e só os contextos de sistema operacional e de runtime. Mas trazia país, região e cidade: o serviço
  os deduz da conexão de quem envia, fora do que o aplicativo manda. A frase "nenhum endereço de rede" da tela de Diagnóstico vale
  para o que o aplicativo envia, e não cobre isso. Abertos: ligar "Prevent Storing of IP Addresses" no projeto do serviço e ver, com
  um evento de teste, se a localização some; e ajustar o texto da tela de Diagnóstico para não prometer mais do que acontece.
- **O que o relatório não identifica.** Ele não diz a organização nem o projeto de quem o enviou (decisão 3). Auditar por licença
  exigiria um identificador de organização opcional, definido pelo administrador e declarado no aviso; não foi decidido.
  O que se pode dizer aos clientes está em [transparencia-de-dados.md](../../transparencia-de-dados.md).

## O host (Rust)

O host entrou no envio com a mesma regra da interface, em `desktop/host/src-tauri/src/error_reporting/`:

- **O que captura.** Os pânicos de qualquer thread do host e as falhas inesperadas que ele vê do motor (o motor que não sobe e
  o que cai, que não tem como relatar a si mesmo). Cada evento leva `component=host`, `release` (a versão do pacote) e
  `environment` (`debug` ou `release`).
- **O SDK.** `sentry` 0.49.5 (MIT, versão fixada), só com `backtrace`, `contexts`, `panic` e `transport`: sem imagens de
  depuração, métricas, logs nem sessões. O SDK é montado sem as integrações padrão e sem ler as variáveis `SENTRY_*` do
  ambiente da pessoa. Os pânicos passam por um gancho próprio que fala direto com o cliente, porque os hubs por thread do SDK
  não enxergam um cliente ligado depois de a thread existir, e a escolha pode mudar com o aplicativo aberto. O SDK não tem
  como desligar o relatório de eventos descartados; como a limpeza nunca descarta um evento, ele leva só contadores zerados.
- **A limpeza** (`before_send`) usa a mesma `redact` do registro do diagnóstico (`redaction.rs`, uma regra só) na mensagem e no
  texto da exceção, troca caminhos de arquivo da pilha por marcador e remove usuário, nome da máquina, requisição, migalhas,
  dados extras, módulos e threads. Só ficam os contextos de sistema operacional e runtime.
- **O destino** é lido na compilação (`SPOCK_SENTRY_DSN`, via `option_env!`), vazio por padrão e fora do repositório. Sem ele,
  ou com um valor que não seja um endereço, o módulo não faz nada. É o mesmo segredo de build que a interface recebe como
  `VITE_SENTRY_DSN`; o build de distribuição precisa definir os dois.
- **O consentimento.** A interface é a fonte da escolha: chama o comando `set_error_reporting(enabled)` na abertura e a cada
  mudança. O host guarda o último valor em `error-reporting.json` na pasta de dados do aplicativo, para valer já na abertura
  seguinte, antes de a interface carregar. Sem arquivo é ligado, mas só se o host conseguir gravar o arquivo; se não consegue,
  o envio fica desligado, como na decisão 2. Arquivo corrompido fica desligado. Desligar fecha o cliente do SDK na hora. A
  interface manda "desligado" também quando o build dela não tem destino, para o host nunca enviar enquanto a tela diz que nada
  é enviado.

### Contrato com o motor

O motor envia os erros dele pelo mesmo destino e pela mesma regra de consentimento. O host só passa o necessário, por variáveis
de ambiente definidas ao iniciar o processo do motor:

| Variável | Valor | Quando |
| --- | --- | --- |
| `SPOCK_ERROR_REPORTING` | `on` | só com o envio ligado e com destino |
| `SPOCK_SENTRY_DSN` | o destino compilado | junto com a anterior |
| `SPOCK_RELEASE` | a versão do pacote | junto com a anterior |

Com o envio desligado, ou sem destino, o host não define nenhuma das três. A mudança de escolha vale para o motor **na próxima
abertura do aplicativo**: o processo em execução não muda de ambiente. A interface diz isso na seção "Envio de erros". O motor
marca os eventos dele com `component=motor`. O motor herda o ambiente de quem abriu o aplicativo e o host não remove variáveis
de lá: quem define `SPOCK_ERROR_REPORTING` por conta própria no sistema está ligando o envio do motor de propósito.

## Alternativas rejeitadas

- **Desligado por padrão (a primeira versão desta ADR):** respeita melhor a promessa original, mas quase ninguém liga, e o produto
  continuaria sem saber o que quebra em campo, que é o motivo desta decisão.
- **Só relatório manual:** mantém tudo como está, e o produto continua sem saber o que quebra.
- **Gravação de sessão e rastreamento de desempenho:** capturariam o que está na tela (nomes de projeto, trechos de código) e o
  tempo de cada chamada. Não são necessários para corrigir um erro.
