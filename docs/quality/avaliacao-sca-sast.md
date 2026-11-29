# Avaliação: SCA e SAST (Q3, primeira fatia)

> Escrita em 2026-11-29, antes do código. Responde: de onde vêm os dados de vulnerabilidade, sob que licença, o que sai do
> computador, e o que dá para implementar com segurança agora. A implementação desta fatia está descrita na seção 6.

## 1. Decisão

- **SCA (análise das dependências): implementada**, só para as dependências que a alteração acrescentou ou mudou, só com o
  pedido explícito da pessoa em cada revisão, consultando o **OSV** (`api.osv.dev`).
- **SAST (análise estática de código): só avaliada.** Não se instala nem se empacota nada. Ver a seção 5.
- O scanner de segredos que já existe (`QR-SEC-001` a `003`) não é duplicado: segredo continua sendo dele.

## 2. De onde vêm os dados (SCA)

| Fonte | Ecossistemas | Como roda | Por que não é a escolha desta fatia |
| --- | --- | --- | --- |
| **OSV** (API HTTPS aberta) | npm, PyPI, Go, crates.io, NuGet, Maven e outros, num só formato | Um `POST` com ecossistema, nome e versão de cada pacote; o aviso completo vem de um `GET` por identificador | É a escolha: uma chamada serve os cinco ecossistemas que o motor lê, sem instalar nada e sem rodar código do projeto |
| `npm audit` | npm | Envia a árvore de dependências do projeto ao registro, que consulta a base de avisos do GitHub | Roda o npm do projeto e depende do arquivo de bloqueio |
| `pip-audit` | PyPI | Base de avisos da PyPA (ou OSV, por opção) | Precisa estar instalado; resolve o ambiente |
| `cargo audit` | crates.io | Baixa o banco RustSec do GitHub | Precisa estar instalado e baixa um repositório inteiro |
| `govulncheck` | Go | Base de vulnerabilidades do Go, com análise de alcance (só o que o código chama) | Compila o projeto; é o melhor para alcance, e fica como evolução |
| `dotnet list package --vulnerable` | NuGet | Avisos do feed NuGet | Roda o SDK do projeto; o formato exato não foi conferido nesta avaliação |
| Dependency-Check (OWASP) | Vários, por CPE | Base NVD, grande e lenta | Muito pesado para uma revisão; casamento por CPE gera falso positivo |

As ferramentas oficiais dão resultados melhores em dois pontos (versão resolvida pelo arquivo de bloqueio e alcance do
código), mas cada uma exige instalação, roda código do projeto e fala com a rede por conta própria. Elas continuam possíveis como
verificações do projeto (o catálogo de verificações já roda comandos que a pessoa escolhe e autoriza).

## 3. Licenças

- O OSV não tem uma licença única de dados: cada fonte mantém a sua. Para os cinco ecossistemas lidos aqui, as fontes são
  CC-BY 4.0 (GitHub Advisory, PyPA, Go) ou CC0 (RustSec). Algumas fontes de distribuições Linux são CC-BY-SA ou CC-BY-NC-ND
  e **não são usadas**: o motor consulta só pacotes de linguagem.
- A documentação do OSV não declara licença nem termos de uso para a **API** em si, e diz que hoje não há limite de uso. Não
  é uma garantia: o serviço pode mudar. Por isso falha de rede, de formato ou de limite vira "a consulta não rodou", nunca
  aprovação.
- O motor guarda e mostra só o identificador do aviso (`GHSA-...`, `CVE-...`), a gravidade e a versão corrigida, e liga ao
  `osv.dev` para o texto. O **texto livre** dos avisos não é copiado, nem para a tela nem para o relatório: respeita a
  atribuição das fontes e evita levar texto de terceiros ao pedido de correção que vai para um agente.

## 4. O que sai do computador

Só quando a pessoa marca a opção, e só isto:

- para cada dependência acrescentada ou alterada no diff: o ecossistema, o nome do pacote e a versão declarada (por exemplo
  `npm`, `lodash`, `4.17.15`); no máximo 100 por revisão; depois, o identificador de cada aviso encontrado.

E nunca: caminho de arquivo, nome do projeto, trecho de código, credencial, cabeçalho de identificação, dados da pessoa.

Limitação que a tela precisa dizer: **o nome de um pacote interno (privado) da empresa também sai**, porque o motor não sabe
distinguir pacote público de privado. A pessoa decide por revisão. O resultado da consulta fica só no relatório local, e a
trilha de auditoria registra quantos pacotes foram enviados (sem a lista).

## 5. SAST: só avaliação

- **Semgrep.** O motor da versão aberta tem licença LGPL-2.1. As **regras** mantidas pelo projeto Semgrep passaram a ficar sob a
  Semgrep Rules License v1.0, que **não é uma licença aberta**: uso interno, sem redistribuir as regras nem oferecê-las como
  serviço. Empacotar essas regras num instalador do Spock seria redistribuí-las, então **não se empacota**. Regras de
  terceiros no registro mantêm a licença de origem.
- **Opengrep** é um fork do motor aberto (LGPL-2.1, a partir da versão 1.100.0 do Semgrep), criado em reação à mudança de
  licença das regras. Resolve o motor, não as regras: elas continuariam sendo da pessoa ou de uma fonte com licença compatível.
- **Cobertura por stack não foi medida aqui.** A documentação das ferramentas lista suporte às linguagens principais, mas a
  qualidade das regras por stack (.NET, Rust, Java com Spring) só se conhece rodando contra projetos reais, e isso não foi feito.
- **Recomendação:** não empacotar nem instalar. Quando houver demanda, tratar o Semgrep (ou o Opengrep) instalado pela pessoa
  como mais uma **verificação do projeto**, descoberta por um arquivo de configuração do próprio projeto (`.semgrep.yml`),
  com comando montado pelo motor, autorização por revisão e resultado normalizado como achado `security`. As regras seriam as
  do projeto, e o Spock não distribuiria nenhuma.

## 6. O que esta fatia entrega

- **Entrada:** só as linhas adicionadas dos manifestos (`package.json`, `*.csproj` e `*.props`, `requirements*.txt` e
  `pyproject.toml` com `==`, `go.mod`, `Cargo.toml`). Uma linha reescrita com o mesmo pacote e a mesma versão (a vírgula que
  sobrou) não conta como alteração.
- **Fora:** arquivo de bloqueio, Maven e Gradle, dependência transitiva, dependência que já existia e não mudou, alcance do
  código e conformidade de licença das dependências. O relatório diz isso.
- **Achado** (`QR-DEP-001`, categoria `security`, juiz "Vulnerabilidades das dependências"): evidência é a linha do manifesto
  com o pacote e a versão.
  - Gravidade: a da base, com crítica limitada a alta (para o risco ainda poder ser aceito por uma pessoa); sem gravidade vira
    média.
  - Confiança: **confirmado** (e portanto bloqueia) só quando a versão é a que o projeto instala (pin exato) e a base a classifica
    como alta ou crítica. Com `^` ou `~` a versão é um piso e o gerenciador pode instalar outra: fica como **heurística**, para
    conferir. A base diz que a versão é afetada; não diz que o código chama o trecho, e o achado afirma só o primeiro.
- **Falha de rede, de formato ou de fonte:** o juiz fica `not_run` com o código da falha, nenhum achado nasce, e a revisão não
  passa de "aprovada com ressalvas". Nada para consultar também fica `not_run`, com o motivo.
- **Não é feito por Boot, MCP nem modelo:** o parâmetro `scanDependencies` só existe em `quality.review.start`, e a capacidade
  de Boot não o envia.
