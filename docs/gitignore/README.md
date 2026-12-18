# .gitignore por stack

Os repositórios que o Spock cria ou toca não devem publicar arquivo gerado nem arquivo local: `bin/`, `obj/`, `node_modules/`,
`dist/`, caches, `.env`, chaves, pastas de IDE e o estado local do próprio Spock. Este documento descreve a regra, o bloco
gerenciado e onde cada parte vive.

## 1. A regra

1. O Spock **detecta as stacks** do projeto olhando os arquivos de marca (até 4 níveis de pasta) e monta o `.gitignore` da
   raiz com as regras de cada uma. As regras comuns valem sempre.
2. O arquivo da pessoa **nunca é sobrescrito**. O Spock só acrescenta (ou atualiza) um **bloco gerenciado**; tudo o que está fora
   dele fica byte a byte como estava: ordem, comentários, quebra de linha (LF ou CRLF) e codificação (UTF-8 com ou sem BOM).
3. Regra que a pessoa já escreveu, ou que já cobre o mesmo caminho, **não é repetida**. Uma negação dela (`!obj/`) é respeitada.
4. Nada é gravado sem a pessoa ver: no esqueleto vira um passo do plano (G1), na preparação de repositório existente vira um item
   com "o que será acrescentado" e na tela Configurar vira um cartão com aprovação.
5. Nada versionado é removido sozinho. O Spock só **avisa** e mostra o comando seguro (`git rm -r --cached -- <caminho>`).

### Stacks reconhecidas

| Stack | Arquivos de marca |
| --- | --- |
| .NET | `*.sln`, `*.slnx`, `*.csproj`, `*.fsproj`, `*.vbproj` |
| Node, TypeScript, React, Vite | `package.json` (Next, Nuxt e SvelteKit pelas dependências, com a pasta de saída própria) |
| Python | `pyproject.toml`, `setup.py`, `Pipfile`, `requirements*.txt` |
| Java | `pom.xml`, `build.gradle*` |
| Go | `go.mod` |
| Rust | `Cargo.toml` |
| Flutter, PHP, Ruby | `pubspec.yaml`, `composer.json`, `Gemfile` |

Em monorepo, o `.gitignore` da raiz cobre as subpastas (`bin/` casa em qualquer nível), então não há um arquivo por pasta nem
regra duplicada. O grupo "comum" traz: `.env` e `.env.*` (menos `.env.example`, `.env.sample`, `.env.template`), `*.pem`, `*.key`,
`*.p12`, `*.pfx`, `id_rsa`, `id_ed25519`, `*.log`, `.DS_Store`, `Thumbs.db`, `Desktop.ini`, `.idea/`, `.vscode/` (mantendo
`settings.json`, `tasks.json`, `launch.json` e `extensions.json`), `*.swp` e as linhas do estado local do Spock.

## 2. O bloco gerenciado

```gitignore
# spock:begin gitignore (gerenciado pelo Spock Studio: ele reescreve só o que está entre estas duas marcas)
# Segredos e arquivos locais
...regras, por grupo, cada um com seu comentário...
# spock:end gitignore
```

- Os marcadores são comentários de `.gitignore` (`#`), não os de HTML usados nos outros arquivos gerenciados.
- Rodar de novo sem mudança no projeto **não altera nada** (idempotente). Se uma stack nova aparece, só o bloco é reescrito.
- Se não falta regra nenhuma, o bloco some do cálculo e o estado é "ok".
- Marcador quebrado, duplicado ou fora de ordem, ou arquivo em UTF-16: o estado é **bloqueado** e o Spock não escreve. Ele diz o
  motivo; a pessoa corrige à mão.
- Estados mostrados na tela: `ok`, `será criado`, `será complementado com N regras` e `bloqueado`.

## 3. Onde o Spock aplica

| Momento | O que acontece | Código |
| --- | --- | --- |
| Projeto novo (esqueleto) | passo **G1** do plano grava ou complementa o `.gitignore` da raiz, com a conferência `gitignore` | `Scaffold/ScaffoldPlan.cs`, `Scaffold/ScaffoldChecks.cs` |
| Repositório existente (Configurar) | métodos `gitignore.plan` (lê, não grava) e `gitignore.apply` (grava com diff aprovado, backup, diário e reversão) | `GitIgnore/GitIgnoreService.cs`, `Protocol/GitIgnoreRequestHandler.cs` |
| Ambiente isolado da tarefa | passo `gitignore` da preparação, só quando a base tem stack reconhecida: complementa o arquivo na pasta da tarefa e faz **um commit só dele** (`chore(spock): complementa o .gitignore com o que o projeto gera`); a pasta original não muda. Esse commit não conta como "trabalho que se perderia" no descarte do ambiente nem como atividade da pessoa | `GitIgnore/GitIgnoreTaskService.cs` |
| Entrega (revisão de código) | regra `QR-GIT-001` bloqueante (ver abaixo) | `Quality/ChangeDetectors.cs`, `Quality/ReviewRules.cs` |

O `gitignore.apply` usa o tipo de execução de segurança (escopo `SecurityFix`, que só permite o `.gitignore` da raiz), por isso a
linha do tempo o mostra como "Correção de segurança".

## 4. Proteção da entrega

`GeneratedFiles.Find` olha a lista de arquivos versionados (`git ls-files`) ou os arquivos alterados e separa o que não devia
estar lá:

- **Gerado:** `node_modules/`, `__pycache__/`, `.venv/`, `.vs/`, `.next/`, `.nuxt/`, `.svelte-kit/`, `.turbo/`, `.vite/`,
  `.gradle/`, `.dart_tool/`, `TestResults/`, `*.pyc`, `*.class`, `*.suo`, `*.user`. `bin/` e `obj/` só contam ao lado de um
  `*proj`; `dist/`, `build/`, `coverage/` e `target/` só ao lado do arquivo da stack certa (`package.json`, `pom.xml`,
  `Cargo.toml`...). Uma pasta `bin/` de scripts, sem projeto, não é acusada.
- **Segredo:** arquivos sensíveis conhecidos (`.env`, chaves).

Uma pasta inteira vira uma linha só, com a contagem de arquivos. Pasta de saída que existe no disco mas está ignorada não é
problema: só o que está **versionado** (ou entrando na alteração) conta.

Na revisão de código, o que entrou na alteração vira o achado **`QR-GIT-001`** ("Arquivo gerado ou dependência instalada entrou
na alteração"): determinístico, confirmado, severidade alta, modo bloqueante e **obrigatório** (piso: o projeto pode endurecer, nunca
afrouxar). A sugestão traz o comando `git rm -r --cached -- <pasta>`. Arquivo apagado na alteração não conta. O Spock nunca executa
esse comando por conta própria.

## 5. O que não está provado

- A tela não foi vista no app instalado nem contra um repositório real; os testes cobrem o motor com git real em pasta temporária
  e a interface com Vitest.
- Linux e macOS não foram testados (a lógica é a mesma, mas as suítes rodaram só no Windows).
- A lista de regras por stack é conservadora: stack fora da tabela recebe só o grupo comum.
- O `gitignore.apply` herda o rótulo "Correção de segurança" na linha do tempo. Um tipo de execução próprio fica para depois.
