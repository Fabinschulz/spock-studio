<p align="center">
  <img src="desktop/ui/public/favicon.svg" alt="Spock Studio" width="96" height="96">
</p>

<h1 align="center">Spock Studio</h1>

<p align="center">
  <strong>A IA que a sua equipe já usa, agora com memória, regras e confiança.</strong><br>
  Funciona com Claude Code, Cursor e Codex, e com modelos da OpenAI, Anthropic e Google. Roda no seu computador.
</p>

<p align="center"><em>A IA propõe. O motor decide. A pessoa aprova.</em></p>

---

A IA já escreve código. O difícil é fazê-la trabalhar do jeito do **seu** projeto, sem inventar e sem perder o controle.

O **Spock Studio** é o aplicativo que resolve isso. Ele aprende o seu projeto, entrega o contexto certo ao agente que você
já usa e cuida para que nada seja gravado sem plano, aprovação e volta.

SPOCK vem de *System of Programming, Organization, Code and Knowledge*.

## Antes e depois

| Sem o Spock | Com o Spock |
| --- | --- |
| Cada pessoa configura a IA do seu jeito | Regras, skills e agentes iguais para o time, por stack, com versão |
| O agente adivinha como o projeto funciona | O agente recebe o contexto certo, com origem e frescor |
| O código da IA vai para o PR sem critério | Juízes conferem cada achado no diff antes de alguém aprovar |
| Mudança grande é um salto no escuro | Todo plano tem diff, aprovação e botão de desfazer |
| Mais uma ferramenta que quer ler o seu código | Tudo no seu computador, sem servidor nem login do fornecedor |

## O que o Spock faz por você

- **Padroniza a IA sem esforço.** O Harness grava regras, skills, agentes e hooks no projeto, por stack, para Claude Code,
  Cursor e Codex. Sempre com plano, diff e reversão.
- **Faz o agente conhecer o projeto.** Contexto com origem e frescor, entregue por MCP: código, decisões, conhecimento
  aprovado por uma pessoa e histórico do projeto.
- **Revisa o que a IA entregou.** Juízes com critérios escritos conferem segurança, arquitetura, qualidade e regressão. O
  modelo só propõe; o motor confere cada achado no diff.
- **Leva o legado até a nuvem.** Análise de arquitetura, plano de modernização e infraestrutura como código (OpenTofu e
  Terraform), tudo aprovado passo a passo.
- **Dá números em que se pode confiar.** Indicadores, riscos e previsões a partir do Jira e do GitHub, com respostas que
  mostram a evidência e nunca inventam número.

Útil para times de plataforma e arquitetura, tech leads, gestão de engenharia, DevOps e segurança.

## Seu código fica com você

O Spock roda no seu computador. Não há servidor nem login do fornecedor, e código, arquivos, pedidos e nomes de projeto não
saem dele. As chaves ficam no cofre do sistema. Você escolhe o modelo (OpenAI, Anthropic ou Google) e como chamá-lo: chave de
API, Claude Code CLI com a sua assinatura, ou o próprio agente da sua sessão ([Modos de modelo](docs/modos-de-modelo/DESENHO.md)).
Tudo o que sai e o que nunca sai está em [Transparência de dados](docs/transparencia-de-dados.md).

## Como funciona, em três passos

1. **Conecte o projeto.** O Spock lê o código e a documentação e monta o conhecimento do projeto, tudo localmente.
2. **Trabalhe na sua IDE.** O agente consulta o Spock por MCP e já chega sabendo as regras e o contexto do projeto.
3. **Revise e aprove.** O Spock confere o que a IA entregou e só grava o que você aprovar, sempre com volta.

## Comece por aqui

1. [Rode o Spock localmente](#rodando-localmente).
2. [Conecte a sua IDE](#usando-o-spock-na-sua-ide) aplicando o Harness a um projeto.
3. Veja o que vem a seguir no [Roadmap](docs/ROADMAP.md).

## Como o projeto é organizado

| Pasta | O que é | Tecnologia |
| --- | --- | --- |
| [`desktop/ui`](desktop/ui) | Interface do aplicativo | React 19, TypeScript, Vite, MUI e [`@mariliz/ui-kit`](https://www.npmjs.com/package/@mariliz/ui-kit) |
| [`desktop/host`](desktop/host) | Casca desktop: janela, terminal, cofre e ciclo de vida do motor | Tauri 2 (Rust) |
| [`desktop/launcher`](desktop/launcher) | O comando `spock`, usado pelas IDEs para chamar o motor | Rust |
| [`runtime`](runtime) | O motor: casos de uso, protocolo com o host, servidor MCP e CLI | .NET 10 |
| [`intelligence`](intelligence) | Fluxos de IA, agentes, conhecimento e memória | Python 3.14 e LangGraph |
| [`contracts`](contracts) | Esquemas JSON e fixtures do protocolo entre as camadas | JSON Schema |
| [`scripts`](scripts) | Build, empacotamento, validação e verificação local | Python e PowerShell |
| [`docs`](docs/README.md) | Arquitetura, decisões, roadmap e conformidade | Markdown |

A interface fala com o host (Rust), que sobe o motor (.NET) como processo filho; o motor, por sua vez, sobe o runtime de IA em
Python. A arquitetura completa está em [`docs/architecture`](docs/architecture).

## Rodando localmente

### 1. Instale as ferramentas

Os links levam à página de download oficial de cada ferramenta. As versões abaixo são as que o repositório exige.

| Ferramenta | Versão | Para quê | Download |
| --- | --- | --- | --- |
| Git | qualquer recente | Clonar o repositório | [git-scm.com/downloads](https://git-scm.com/downloads) |
| Node.js | 22 ou superior | Interface e CLI do Tauri | [nodejs.org/en/download](https://nodejs.org/en/download) |
| pnpm | 12.21.0 | Gerenciador de pacotes do monorepo | [pnpm.io/installation](https://pnpm.io/installation) |
| .NET SDK | 10.0.404 ou superior | Motor (`runtime`) | [dotnet.microsoft.com/download/dotnet/10.0](https://dotnet.microsoft.com/download/dotnet/10.0) |
| Python | 3.14 | Inteligência e scripts de build | [python.org/downloads](https://www.python.org/downloads/) |
| Rust | 1.90 ou superior | Host e lançador | [rustup.rs](https://rustup.rs/) |

Pré-requisitos do sistema, exigidos pelo Tauri (detalhes em [v2.tauri.app/start/prerequisites](https://v2.tauri.app/start/prerequisites/)):

- **Windows 10 ou 11:** [Microsoft C++ Build Tools](https://visualstudio.microsoft.com/visual-cpp-build-tools/) com a carga
  "Desenvolvimento para desktop com C++", e o [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) (já vem no
  Windows 11).
- **Linux (Ubuntu 22.04 ou equivalente):** as bibliotecas do WebKitGTK.

  ```bash
  sudo apt-get update
  sudo apt-get install -y libwebkit2gtk-4.1-dev build-essential curl wget file libxdo-dev libssl-dev libayatana-appindicator3-dev librsvg2-dev patchelf
  ```

O repositório fixa a versão do pnpm no `package.json`. Com o Node.js instalado, o jeito mais simples de obtê-la é:

```powershell
corepack enable
```

Confira se tudo está no `PATH`:

```powershell
git --version; node --version; pnpm --version; dotnet --version; python --version; cargo --version
```

> O `python` do `PATH` precisa ser o 3.14: o bytecode da inteligência só carrega na mesma versão menor do interpretador que
> vai embarcado no app. Com mais de um Python instalado, aponte o build com `$env:MARILIZ_BUILD_PYTHON = 'C:\caminho\para\python.exe'`.

### 2. Clone e instale as dependências

```powershell
git clone https://github.com/Fabinschulz/spock-studio.git
```

```powershell
cd spock-studio
```

```powershell
pnpm install --frozen-lockfile
```

```powershell
python scripts/package-intelligence.py dev
```

O último comando instala as dependências Python da inteligência (com hash verificado) em `intelligence/packages`. Os testes do
motor precisam dessa pasta.

### 3. Monte o motor e o runtime de IA

O app desktop leva o motor .NET como processo filho (*sidecar*), o lançador `spock` e o Python da inteligência. Sem esta etapa,
a janela abre, mas o motor não responde e nenhum projeto é autorizado.

**Windows** (PowerShell):

```powershell
.\scripts\build-runtime.ps1 -FetchPython
```

O script publica o motor, compila o lançador, baixa e poda o CPython do
[python-build-standalone](https://github.com/astral-sh/python-build-standalone) e empacota a inteligência. A primeira execução
baixa dezenas de megabytes.

**Linux:** os mesmos passos que a CI executa.

```bash
dotnet publish runtime/Mariliz.Runtime/Mariliz.Runtime.csproj -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist/runtime/linux-x64
mkdir -p desktop/host/src-tauri/binaries
cp dist/runtime/linux-x64/Mariliz.Runtime desktop/host/src-tauri/binaries/mariliz-runtime-x86_64-unknown-linux-gnu
cargo build --release --locked --manifest-path desktop/launcher/Cargo.toml --target x86_64-unknown-linux-gnu
cp desktop/launcher/target/x86_64-unknown-linux-gnu/release/spock desktop/host/src-tauri/binaries/spock-x86_64-unknown-linux-gnu
python scripts/package-intelligence.py bundle --resources desktop/host/src-tauri/resources --python x86_64-unknown-linux-gnu
```

O macOS está fora da primeira versão (veja [Distribuição](docs/distribuicao.md)).

### 4. Abra o aplicativo em modo de desenvolvimento

```powershell
pnpm --filter @mariliz/desktop-host tauri dev
```

O comando sobe o servidor de desenvolvimento da interface em `http://localhost:1420` (a porta é fixa: se estiver ocupada, o
comando falha), compila o host em Rust e abre a janela do Spock Studio. A primeira compilação do Rust leva alguns minutos.

Dicas:

- Feche o Spock Studio instalado antes de abrir o de desenvolvimento: os dois compartilham o identificador e o app aceita uma
  instância por vez.
- Para trabalhar só na interface, no navegador, use `pnpm ui:dev`. As funções que dependem do host (motor, terminal, pastas)
  só funcionam dentro da janela do Tauri.
- Um build local não tem destino para o envio de relatórios de erro: nada é enviado. O destino só entra no build do `master`
  pela CI ([ADR-0012](docs/architecture/adr/0012-envio-de-relatorios-de-erro.md)).

## Comandos do dia a dia

Na raiz do repositório:

| Comando | O que faz |
| --- | --- |
| `pnpm ui:dev` | Interface no navegador, com recarga automática |
| `pnpm ui:typecheck` | Checagem de tipos da interface |
| `pnpm ui:lint` | ESLint da interface |
| `pnpm --filter @mariliz/desktop-ui format` | Formata a interface com o Prettier |
| `pnpm ui:test` | Testes da interface (Vitest) |
| `pnpm ui:build` | Build de produção da interface |
| `dotnet test runtime/Mariliz.sln --nologo` | Testes do motor |
| `python -m unittest discover -s intelligence/tests -p "test_*.py"` | Testes da inteligência |
| `cargo test --locked` em `desktop/host/src-tauri` ou `desktop/launcher` | Testes do host e do lançador |

### Verificar tudo antes do push

O `verify` roda na sua máquina os mesmos gates da CI (motor, inteligência, interface e host) e resume o resultado. Cada gate
grava o log completo numa pasta temporária; no terminal aparece só o resumo e o fim do log do que falhou.

```powershell
python -m pip install ruff==0.17.4
```

```powershell
pnpm verify
```

Opções úteis:

```powershell
python scripts/verify.py --only ui host        # só os grupos pedidos: motor, inteligencia, ui, host
python scripts/verify.py --fail-fast           # para no primeiro gate que falhar
python scripts/verify.py --repeat 3            # roda 3 vezes para pegar teste intermitente
python scripts/verify.py --install-hook        # instala um pre-push que roda o verify
```

## Gerando o instalador

Depois de montar o motor e o runtime de IA (passo 3), em `desktop/host`:

```powershell
cd desktop/host
pnpm tauri build --target x86_64-pc-windows-msvc --bundles nsis
```

No Linux, use `--target x86_64-unknown-linux-gnu --bundles deb`. O instalador sai em
`desktop/host/src-tauri/target/<alvo>/release/bundle`. Os instaladores não são assinados na primeira versão; o que cada sistema
exige, o aviso do SmartScreen e a conferência do SHA-256 estão em [Distribuição](docs/distribuicao.md).

## Usando o Spock na sua IDE

O Spock expõe um servidor MCP local e o comando `spock`, e o Harness grava o arquivo de configuração no projeto (por exemplo,
`.mcp.json` para o Claude Code ou `.cursor/mcp.json` para o Cursor). Depois de aplicar o Harness a um projeto no aplicativo, abra
a pasta na IDE e o agente passa a reconhecer o Spock. Ferramentas compatíveis:

- [Claude Code](https://claude.com/product/claude-code)
- [Cursor](https://cursor.com/downloads)
- Codex

## Documentação

O índice completo está em [`docs/README.md`](docs/README.md). Para começar:

| Documento | Conteúdo |
| --- | --- |
| [Roadmap](docs/ROADMAP.md) | O que está em andamento, pendente e à espera de decisão |
| [Arquitetura do motor](docs/architecture/backend-architecture.md) | Camadas do .NET, protocolo e portas |
| [Arquitetura da interface](docs/architecture/frontend-architecture.md) | Estrutura do React e padrões de tela |
| [Decisões de arquitetura (ADRs)](docs/architecture/adr) | O porquê das escolhas técnicas |
| [Modos de modelo](docs/modos-de-modelo/DESENHO.md) | Chave, CLI e Sessão |
| [Distribuição](docs/distribuicao.md) | Instaladores, plataformas e envio de erros |
| [Conformidade de licenças](docs/compliance/README.md) | Licenças, SBOM e avisos de terceiros |
| [Transparência de dados](docs/transparencia-de-dados.md) | O que sai e o que nunca sai do computador |

## Contribuindo

1. Crie uma branch a partir de `master`.
2. Rode `pnpm verify` antes de abrir o pull request.
3. Se mudar a versão do `@mariliz/ui-kit` ou um lockfile, regenere o inventário de licenças no mesmo PR:
   `python docs/compliance/tools/generate_sbom.py`.
4. Se mudar de propósito o formato que o runtime devolve, regenere as fixtures de contrato com `MARILIZ_UPDATE_GOLDEN=1 dotnet test`
   e revise o diff.

Convenção de texto: sem travessão em código e interface; valor ausente aparece como "sem dado".

## Licença

Software proprietário. Os avisos de licenças de terceiros ficam em [`docs/compliance`](docs/compliance/README.md) e são
exibidos na tela **Sobre** do aplicativo.
