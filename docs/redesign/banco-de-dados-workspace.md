# Redesign do desktop: área de trabalho e o módulo Banco de dados

Primeira entrega do redesign da interface do Spock Studio. O módulo Banco de dados foi o escolhido para abrir o caminho:
ele tem lista, edição, painéis de trabalho e dados reais, então exercita todo o padrão de "área de trabalho" que os outros
módulos vão reaproveitar.

## 0. Como esta entrega foi feita (e o que não foi visto)

- As imagens da tela atual e as de referência citadas no pedido **não chegaram** a quem implementou. O diagnóstico vem do
  código e do comportamento da tela rodando, não de comparação visual com as referências.
- As capturas de "depois" foram feitas com o motor **simulado** (um mock do host Tauri, só para olhar a interface); os
  nomes de banco, tabelas e linhas das imagens são inventados para a conferência e não existem no produto. O comportamento
  contra bancos reais segue como estava: só o SQLite foi exercitado de verdade (ver `docs/ROADMAP.md`).
- O motor .NET não foi tocado **na primeira entrega**; a segunda (seção 9.1) corrigiu nele a chave da senha no cofre. Tudo o que o pedido listava e o motor não sabe fazer está na seção 7 como lacuna, não como
  botão sem efeito.

## 1. Diagnóstico

| Achado | Onde | Efeito |
| --- | --- | --- |
| Toda tela era uma "página" com margem e rolagem da janela inteira, inclusive as de ferramenta | `Container` + `AppShell` | Consulta e resultado disputavam a rolagem com o resto da página; o explorador usava `calc(100vh - 9rem)` para fingir altura |
| Cadastro, edição, lista e operações dividiam uma aba "Configurar" com um formulário longo embaixo | `database-section.tsx` (567 linhas) | Para trocar uma senha era preciso sair da consulta; nenhum erro por campo, só um aviso único e o botão desabilitado |
| Estado de consulta, plano, esquema e ações num único componente de 211 linhas | `database-studio.tsx` | Difícil de testar por partes e de reaproveitar |
| Tokens que não existem, vivendo de valor de reserva (`--color-surface-elevated`, `--color-surface-muted`, `--color-primary-muted`) | SCSS do estúdio | Cores que não seguem o tema |
| Estados vazios curtos ("Nenhum banco") | explorador, painéis | Sem dizer o que o módulo faz nem o caminho |
| Resultado da conferência de conexão só aparecia como aviso, até a próxima ação | `database-section.tsx` | Nada na linha do banco dizia "visto agora" |

O que **já estava bom e foi mantido**: o shell (barra de atividades, painel de área, paleta de comandos, painel inferior),
os tokens (um arquivo só, tema escuro completo), a biblioteca `@mariliz/ui-kit` (Button, Drawer, TextField, SelectField,
Checkbox, StatusChip, InlineNotice, EmptyState, LoadingState, Disclosure) e o contrato do motor.

## 2. Arquitetura visual

```
┌ Workspace ─────────────────────────────────────────────────────────────────────┐
│ ☰  Projeto / Banco de dados   4 bancos                         [ + Novo banco ] │
├──────────────┬─────────────────────────────────────────────────────────────────┤
│ CONEXÕES  4  │ loja  PostgreSQL  leitor@localhost/loja   [Testar][Editar][Remover]│
│ ● loja       │ [Declarado] [Senha no cofre] [Configurado aqui]                   │
│ ● relatorios │ (avisos: cofre, id do projeto, Node, resultado da última ação)    │
│ ○ legado     ├─ Consulta ─ Estrutura ─ Diagrama ─────────────────────────────────┤
│ ● local      │                                                                   │
│ ──────────── │   painel da aba aberta (rola por dentro, nunca a janela)          │
│ TABELAS  5   │                                                                   │
│ clientes     │                                                                   │
└──────────────┴─────────────────────────────────────────────────────────────────┘
        cadastro e edição: Drawer à direita, com a lista e o trabalho à vista por trás
```

Decisões:

1. **Área de trabalho é um layout, não uma página.** Itens do menu declaram `layout: 'workspace'`; o `AppShell` entrega
   então a área inteira (`Container variant="fill"`), e cada região rola por si.
2. **Lista à esquerda, redimensionável e recolhível**, com a largura lembrada. Em janela estreita (< 864 px) ela passa a
   ficar por cima do conteúdo, fecha ao escolher um item e com Esc.
3. **Três abas de trabalho** (Consulta, Estrutura, Diagrama) em vez de quatro: "Configurar" deixou de ser uma aba e virou
   o painel lateral. Abrir uma tabela (na lista ou na Estrutura) leva sozinho à Consulta.
4. **Cadastro em painel lateral (Drawer)**, em quatro seções: Identificação, Servidor, Acesso, Segurança e limites. O
   SQLite troca Servidor e Acesso por Arquivo.
5. **Estado da conexão no cabeçalho**: declarada ou não, senha no cofre, arquivo encontrado, pronta para a IDE e o
   resultado da última conferência (que também é anunciado como status).
6. **Forma e cor juntas**: ponto cheio para banco pronto, anel vazio para incompleto; texto oculto para leitor de tela.

### Estados cobertos

| Situação | Comportamento |
| --- | --- |
| Lendo bancos | `LoadingState` no centro |
| Erro ao ler | `ErrorState` com "Tentar de novo" |
| Sem banco | Estado vazio com o que se ganha, botão "Novo banco" e a nota sobre o cofre |
| Banco incompleto | Aviso na Consulta com "Completar a configuração"; Estrutura e Diagrama levam ao mesmo painel |
| Lendo esquema, erro, esquema vazio | `SchemaGate` (único para Estrutura e Diagrama) |
| Executando consulta ou plano | `LoadingState` na saída; o botão diz "Executando…" |
| Salvando | Botão "Salvando…" desabilitado; Enter repetido não reenvia; campos travados |
| Validação | Erro por campo, só depois de sair dele ou de tentar salvar; foco vai ao primeiro campo inválido |
| Erro do motor ao salvar | O painel continua aberto, com o que foi digitado e a mensagem dentro dele |
| Remover | `ConfirmAction` com foco na opção segura e texto sobre o que sai do computador |

## 3. Design system

### Criado (em `shared`, reutilizável pelos próximos módulos)

| Peça | Papel |
| --- | --- |
| `Workspace` | Cabeçalho compacto, lista lateral redimensionável e região central; trilha, botão que esconde a lista, sobreposição em janela estreita |
| `TabStrip` | Abas controladas no padrão ARIA (setas, Home, End, só a aba atual no Tab), com ações à direita |
| `Splitter` | Movido de `app/layouts` para `shared`; ganhou `growsToward` para divisórias no lado oposto |
| `useResizablePanel` | Largura, limite e recolhimento persistidos por chave |
| `Container variant="fill"` | A área inteira, sem margem, para telas que dividem o espaço |

### Tokens

- Continua **uma fonte só** (`shared/styles/_tokens.scss`); nada novo foi criado.
- Todo o SCSS do módulo usa só tokens existentes. As reservas inexistentes foram trocadas: `--color-surface-elevated` →
  `--color-surface-raised`, `--color-primary-muted` → `--color-primary-subtle`, e as reservas de `--radius-*` e
  `--font-mono` saíram, porque esses tokens existem.
- Tema escuro é o único tema do produto hoje; nenhuma cor foi escrita fora dos tokens.

### Reutilizado

`Button`, `Drawer`, `TextField`, `SelectField`, `Checkbox`, `StatusChip`, `InlineNotice`, `EmptyState`, `ErrorState`,
`LoadingState`, `Disclosure` (ui-kit); `ConfirmAction`, `SearchField`, `FilterChip` (padrões do produto).

## 4. Bibliotecas

Regra: manter Material UI e `@mariliz/ui-kit` para o genérico; biblioteca especializada só com decisão registrada. **Nenhuma
dependência foi adicionada nesta entrega.**

| Necessidade | Decisão | Motivo e condições |
| --- | --- | --- |
| Editor de SQL | **CodeMirror 6 — entrou** (`@codemirror/lang-sql`, `state`, `view`, `commands`, `language`, `autocomplete`, `@lezer/highlight`) | Não escrever editor do zero. É modular, mantido, MIT, acessível por teclado, sem Worker e funciona no WebView do Tauri. Monaco é maior, exige workers e tem tema difícil de ligar aos tokens. **Licenças e SBOM:** os 14 pacotes novos (os 7 acima mais `@codemirror/streamparser`, `@lezer/common`, `@lezer/lr`, `@marijn/find-cluster-break`, `crelt`, `style-mod`, `w3c-keyname`) são todos **MIT**, entram no bundle da interface (escopo distribuído, faixa permitida pela política), e o inventário, os SBOMs SPDX e CycloneDX e os avisos do instalador foram regenerados (`generate_sbom.py`: `--check` em dia, nenhum componente saiu, `complete: true`). **Peso:** o editor vai no pedaço da rota do banco (`project-database`, cerca de 420 kB, 139 kB comprimido), que só carrega quando a tela abre; o pedaço principal não cresce. **Como liga ao produto:** o dialeto vem do motor do banco (PostgreSQL, MySQL, MariaDB, SQL Server, SQLite), o autocompletar vem do esquema real que a tela já lê, as cores vêm dos tokens, Ctrl/⌘ + Enter executa e o Tab continua saindo do campo. A troca foi um arquivo (`sql-editor.tsx`), mais o tema (`sql-editor-theme.ts`) e `domain/sql-completion.ts`. |
| Mapa de relações | SVG próprio (`er-map.tsx`, `er-layout.ts`) | Já existe, testado, sem dependência; um grafo de bibliotecas só se justifica quando houver posicionamento manual e esquemas grandes |
| Project Brain 3D | **Não implementar agora.** Se vier: grafo 2D de força (`d3-force` ou `sigma`) primeiro; 3D (`three` + `react-three-fiber`) só como opção | O ganho de 3D para navegar relações é discutível, custa bundle (centenas de kB), acessibilidade (sem equivalente em texto) e GPU no WebView. Qualquer visual exige a lista equivalente como caminho principal |
| Editor visual de agentes | **React Flow (`@xyflow/react`)** se for feito | Maduro, MIT, acessível por teclado em boa parte; o modelo de agentes precisa estar estável antes de a tela existir |
| Componentes genéricos | Material UI via ui-kit | Sem substituição indiscriminada |

## 5. O que o módulo faz agora

- **Lista** de conexões com estado e tabelas do banco aberto (com busca quando passa de 8 tabelas); um clique abre as primeiras 100
  linhas na Consulta.
- **Consulta**: editor, Executar (Ctrl/⌘ + Enter), Ver plano (sem executar), resultado e plano em abas, copiar como CSV,
  consultas salvas por projeto e recentes da sessão numa coluna que se abre.
- **Estrutura**: lista de tabelas com linhas e tamanho; detalhe com colunas, chaves, índices e "Ver as primeiras linhas".
- **Diagrama**: mapa SVG com realce das ligações, ou cartões com o destino de cada chave estrangeira, e atualizar.
- **Cadastro e edição** no painel lateral; **Testar conexão** (ou **Conferir arquivo** no SQLite); **Remover**.

### Funcionalidades preservadas (cobertas por teste)

Senha nunca ecoada nem devolvida; porta e limite de linhas validados antes de chamar o motor; fluxo completo do SQLite
(sem senha, aviso de arquivo ausente, editar, conferir, remover); conferência que só abre a porta; leitura do Node só ao
abrir e ao conferir; avisos de cofre indisponível, projeto sem id, Node ausente ou antigo; "Falta declarar o banco no
projeto" com link; confirmação antes de remover; plano sem executar a consulta e motivo quando o motor não dá o plano;
consultas salvas e recentes; mapa com realce; estrutura com índices e aviso de tabela sem índice.

### Acessibilidade

Painéis e abas no padrão ARIA com teclado; foco no primeiro campo inválido; foco devolvido a quem abriu o painel ao
fechá-lo (Esc); estado nunca só por cor; região rolável do resultado alcançável por Tab; nomes de campo e de botão
únicos. A tela passa no axe com a lista, as abas e o painel aberto.

## 6. Segredos

Nenhuma mudança no caminho do segredo. A senha vai do campo ao pedido `database.save`, o motor a leva ao cofre do sistema e
ela não volta. A tela a tira da memória ao fechar o painel (`clear`), nunca a escreve em `localStorage` (só as consultas
salvas vão para lá) e não a repete em nenhum texto; há teste para isso. Erros do motor aparecem como o motor os deu.

## 7. Pedido que o motor não atende (lacunas, sem botão)

| Pedido | Situação | Para entrar |
| --- | --- | --- |
| Túnel SSH | O motor só abre conexão direta | Contrato `database.save` com túnel e guarda da chave no cofre |
| Conexão por URL | Só campos separados | Aceitar e validar URL no motor, sem logar a senha dela |
| Ambientes (dev, homolog, prod) e "projetos de banco" com nome, ícone e cor | O modelo é uma lista de bancos por projeto, com id | Entidade nova no motor e no `spock.yaml` |
| Pastas | Idem | Idem |
| Histórico persistente e por conexão | Só as 15 últimas da sessão e as salvas por nome (neste computador) | Decidir onde guardar (pasta de dados) e retenção |
| Configurações da conexão como área própria | O painel de edição cobre | — |

## 8. Testes

- Módulo: `database-page.test.tsx` (30 casos), `connection-form.test.ts` (13), mais os de domínio já existentes
  (`database-sql`, `er-layout`, `saved-queries`).
- Fundação: `Workspace`, `TabStrip`, `Splitter`, `useResizablePanel` e `layoutOf`.
- Verificação final no fim deste documento.

## 9. Evidências

Capturas em [evidencias/](evidencias/), com o motor simulado.

| Antes | Depois |
| --- | --- |
| ![antes](evidencias/antes-consulta-1440.jpg) | ![consulta](evidencias/depois-consulta-1440.jpg) |

| Estrutura | Diagrama |
| --- | --- |
| ![estrutura](evidencias/depois-estrutura-1440.jpg) | ![diagrama](evidencias/depois-diagrama-1440.jpg) |

| Cadastro com validação | Estado vazio |
| --- | --- |
| ![cadastro](evidencias/depois-cadastro-validacao-1440.jpg) | ![vazio](evidencias/depois-vazio-1440.jpg) |

| 800 px, lista sobreposta | 480 px |
| --- | --- |
| ![lista](evidencias/depois-lista-sobreposta-800.jpg) | ![480](evidencias/depois-480.jpg) |

## 9.1 Segunda rodada: erro ao salvar, formulário, árvore e canvas

Pedido do dono depois de usar a tela com um SQL Server de verdade, com capturas do Kaivor (árvore de conexões e diagrama ER
sobre fundo pontilhado) e do DBeaver (navegação em árvore).

### O erro "Identificador fora do formato esperado."

Era um defeito real do motor, não da tela. A senha de um banco de rede vai ao cofre do sistema com a chave
`db:<projeto>:<banco>`, e os cofres de verdade (DPAPI no Windows, Keychain e Secret Service nos outros) só aceitam o formato
dos identificadores do motor, `conn-` e doze hexadecimais, porque a chave vira nome de arquivo ou argumento de comando. O
cofre falso dos testes antigos aceitava qualquer texto e escondia o defeito.

`DatabaseSecrets.KeyOf` agora deriva a chave por hash (SHA-256 do projeto e do banco, doze hexadecimais): estável, sem
caractere que o cofre recuse e sem o id do banco no nome do arquivo. `DatabaseSecretsTests` segura o formato, a estabilidade e,
no Windows, a ida e volta pelo `DpapiSecretVault` de verdade. **O motor precisa ser recompilado e reiniciado** para a correção
valer; uma senha já salva com a chave antiga não é encontrada e precisa ser digitada de novo ao editar o banco.

### O painel de conexão

| Antes | Agora |
| --- | --- |
| Uma coluna de campos soltos, cada um com ajuda embaixo | Quatro cartões com borda (Conexão, Servidor, Acesso, Segurança e limites), grade de 12 colunas, espaço de 8 px (16 dentro do cartão, 24 entre cartões) |
| Endereço e porta, usuário e senha, um sob o outro | Nome 7 \| Tipo 5; Endereço 8 \| Porta 4; Usuário 6 \| Senha 6; SSL 7 \| Limite 5 |
| Ajuda sob cada campo, desalinhando as linhas | Uma dica por cartão; sob o campo só aparece o erro |
| Salvar fechava o painel sem dizer se o banco respondia | **Testar conexão** (salva a conexão e confere o endereço): grava, confere o endereço e mostra o resultado no painel, que continua aberto; mexer nos campos tira o resultado, que já não vale |
| O nome tinha de ser digitado já no formato do motor | O nome vira identificador enquanto se digita ("Loja Matriz" vira `loja-matriz`) |
| `servidor:1433` dava erro no endereço | Colado, separa endereço e porta na hora; digitado, separa ao sair do campo |

A largura do painel (612 px) é do `Drawer` do kit; um container query empilha os campos se a janela o apertar.
Arquivos: `connection-drawer.tsx` (casca e botões), `connection-fields.tsx` (os cartões), `form-card.tsx`,
`connection-test-result.tsx`.

### A árvore de conexões

`TreeView` (novo, em `shared`) segue o padrão ARIA de árvore: um só item no Tab, Cima/Baixo/Início/Fim andam, Direita abre ou
entra, Esquerda fecha ou sobe, Enter e Espaço ativam. O explorador virou a árvore do DBeaver: **conexão → Tabelas → tabela →
Colunas e Índices**. Um clique na tabela abre as primeiras linhas (como antes); a seta ao lado só abre e fecha. A chave
primária aparece como selo `PK` com texto para o leitor de tela. Só o banco ativo tem o esquema lido, então abrir outra
conexão a torna a ativa. A árvore é montada por `domain/explorer-tree.ts`, sem React.

### O fundo pontilhado

Token `--color-canvas`, `--color-canvas-dot` e `--canvas-dot-gap` (20 px) e o mixin `dot-canvas` em `shared/styles`. Entra
onde há trabalho sobre uma superfície: a área da consulta (o editor e o resultado ficam em cartões com borda por cima) e o
diagrama (mapa e cartões). A Estrutura, que é texto denso, fica lisa. Em modo de alto contraste os pontos somem.

### O pedido dos MCPs com TOML

"Os MCPs com TOML para criar as conexões" não pedia um mecanismo novo: ele já existia (`DatabaseMcp`, `spock db`, o
`.spock/dbhub.toml` e a chave `spock-db` na IDE; ver `CONNECTOR_HUB.md` seção 5.1). Faltava a tela mostrá-lo. Decisão do
dono em 2026-12-06: **uma seção só de leitura**, sem trocar o motor de consulta do app pelo DBHub e sem gravar nada a partir
da tela (o plano do Harness segue como único caminho de escrita, com diff e aprovação).

A aba **IDEs** aparece quando o projeto declara bancos. Mostra, por arquivo, se está em dia, ausente, diferente do que o Spock
geraria ou ilegível: o `.spock/dbhub.toml` e a chave `spock-db` de cada IDE (`.mcp.json`, `.cursor/mcp.json`,
`.codex/config.toml`), e por banco declarado se ele chega à IDE neste computador ou o motivo de ficar de fora. Quando falta
algo, leva a Configurar. O motor compara com as mesmas regras do plano (`DatabaseIdeStatusReader`: `ProjectFileDiffers` e o
hash do trecho gerenciado) e devolve só o estado, nunca o conteúdo dos arquivos, no campo opcional `ide` de `database.list`.
Uma IDE aparece se está em `aiEnvironment`/`aiEnvironments` do `spock.yaml` ou se já tem a chave gravada. Fora desta entrega:
medir se o `spock` está no PATH (o plano já avisa) e rodar o DBHub de verdade.

### Rodada contra um SQL Server real

Em 2026-12-06 o dono passou um banco de teste de SQL Server e o módulo foi exercitado com o motor de verdade (cadastro, teste,
consulta, tabela, Estrutura, Diagrama, erro). Três achados, todos corrigidos nesta entrega:

- **O driver 6.1.2 conectava devagar ou não conectava.** O `Microsoft.Data.SqlClient` 6.1.2 estourava o pré-login (15 s) contra
  um SQL Server 2019 atrás de VPN, enquanto o `System.Data.SqlClient` do Windows conectava em 50 ms. As versões 6.1.0 a 6.1.4
  levam cerca de 5 s e a **6.1.8 leva cerca de 0,2 s**; a 5.2.2 e a 6.0.2 também conectam. A causa dentro do driver não foi
  isolada (não é o MTU da VPN nem o pacote `SNI.runtime`, ambos descartados com testes). O motor passou para 6.1.8. A troca
  trazia o broker de login do Windows (`Microsoft.Identity.Client.Broker`) e o `msalruntime` nativo dele
  (`NativeInterop`), sob uma licença da Microsoft que proíbe redistribuir (cláusula 3e). O Spock só conecta com usuário e
  senha, então os dois ficam **fora do que o motor embarca** (`ExcludeAssets="all"` em `Mariliz.Runtime.csproj`; numa
  biblioteca a exclusão não atravessa a referência de projeto). Conferido com `dotnet publish` (sem `msalruntime` nem
  `Broker.dll`) e com uma conexão real sem eles. Se um dia o Spock oferecer login Entra ID interativo para SQL Server, essa
  licença precisa ser revista antes.
- **Erro do banco chegava como "Falha interna (SqlException)".** Consulta e esquema agora devolvem `DATABASE_INVALID` com o texto
  do próprio banco ("Erro do banco: Invalid object name 'x'."), sem a senha (`DatabaseDriverErrors`); cancelar continua sendo
  cancelamento.
- **Resultado com GUIDs e textos longos virava uma coluna de letras.** A tabela tinha `width: 100%` e `word-break: break-word`:
  com 22 colunas num painel estreito, o navegador encolhia cada coluna a um caractere e a linha chegava a 711 px de altura. A
  tabela agora tem a largura do conteúdo (o quadro rola na horizontal) e cada célula quebra a partir de 60 caracteres.

Conferido ao vivo: `SELECT 1`, `SELECT TOP 100` de uma tabela com 22 colunas (19 linhas), Estrutura com linhas estimadas,
tamanho, chaves e índices (as estatísticas funcionaram), Diagrama com 13 tabelas e 8 relações, e o erro de tabela inexistente.
"Ver plano" segue dizendo que o plano ainda não existe para SQL Server (lacuna da seção 7, não é regressão).

### Aba IDEs com o motor real

Em 2026-12-06 a aba IDEs foi vista com o motor de verdade (`spock` e `mariliz-runtime` compilados, arquivos do Harness
aplicados numa pasta de teste) nos quatro estados do `DatabaseIdeStatusReader`: em sincronia, ausente, diferente e ilegível
(um `.mcp.json` corrompido de propósito). Cada estado mostra o que a IDE lê e o que difere. Dois achados:

- **O plano só escreve o `.mcp.json` quando o `spock` está no PATH.** Sem ele, os componentes de IDE (`ide.mcp`,
  `ide.database-mcp`, hooks) são dispensados e a entrada `spock-db` não é gravada. Isso é o comportamento certo, mas o texto
  antigo ("Pronto para a IDE", "Chega à IDE") prometia mais do que a tela sabe. Os rótulos agora dizem o que é verdade: a
  conexão está **"Configurada aqui"** (cofre e `spock.yaml` deste computador) e a linha da IDE está **"Pronta neste
  computador"** ou **"Fica de fora da IDE"**.
- **O texto de "tabela"/"relação" no plural errado.** "1 relações" aparecia com uma só relação; o diagrama e o aviso do mapa
  usam `plural()`.

### Revisão de acessibilidade (sem leitor de tela real)

O NVDA não pode ser dirigido daqui, então a revisão foi feita sobre a árvore de acessibilidade do navegador, com o axe-core
4.14, e à mão no teclado (ordem de Tab, setas na árvore, Enter e Espaço), nos cinco módulos do redesign. **Isto não substitui
uma passada com o NVDA**; a pendência da seção 10 continua, mas agora só pelo que a fala real de um leitor revelaria.

- Marcos (`main`, `nav`, `aside`), títulos em ordem, regiões `status` e ordem de Tab coerente; contraste conferido.
- **Corrigido:** o mapa do Diagrama era `<svg role="img">` com botões dentro (`nested-interactive`, grave: um leitor de tela
  esconde o que há dentro de uma imagem, e as caixas ficavam inalcançáveis). Agora é `role="group"` com o mesmo nome.
- **Corrigido em parte:** a árvore de conexões (`TreeView`) dava nome ao item só com o título, e o apoio visível (motor,
  tipo da coluna, contagem) entrava como descrição; o axe apontava `label-content-name-mismatch` (WCAG 2.5.3, "rótulo no
  nome"). Agora o nome é "rótulo apoio" (`loja PostgreSQL`) e só o texto que o leitor de tela recebe (`Pronto`, `chave
  primária`) é descrição. A regra, que é experimental, ainda marca os itens com filhos (o `treeitem` aninha o grupo e o axe
  compara o nome com o texto de toda a subárvore) e o selo "PK" (texto visível, mas `aria-hidden`). Zerar isso pede uma árvore
  plana, com `aria-level` e sem aninhar, que é refatoração à parte.
- `aside` e `nav` com nomes repetidos entre módulos: não confundem dentro de uma tela, só no inventário de marcos.

O tema claro não se aplica: o app é só escuro.

### O app Tauri em si e Postgres e MySQL reais

Em 2026-12-07, com a porta da outra sessão livre, o Banco foi exercitado no **app Tauri de verdade** (`tauri dev`, motor
publicado, WebView2 dirigido pelo CDP) contra um PostgreSQL 17 e um MySQL 8.4 em contêineres locais, com tabelas `clientes`,
`pedidos` e `itens` ligadas por chave estrangeira. Os contêineres, as imagens e a pasta de dados foram apagados no fim.

- **Cadastro e cofre:** o formulário gravou a conexão e a senha foi para o cofre; a árvore listou as 3 tabelas de cada banco.
- **Consulta:** 25 linhas em cada um; uma junção com `GROUP BY` no Postgres; um erro de sintaxe voltou como "Erro do banco:
  <texto do MySQL>" e um `DELETE` foi recusado ("Só consultas de leitura"), com a tabela intacta (25 linhas conferidas no banco).
- **Estrutura:** colunas, tipos, chave primária e índices (`clientes_pkey`, `PRIMARY`, `email` único) dos dois. O Postgres
  mostrou "linhas desconhecidas" nas tabelas que nunca rodaram `ANALYZE`, que é o que o catálogo sabe; o MySQL, `~25 linhas`.
- **Diagrama:** "3 tabelas e 2 relações" nos dois, 3 caixas e 2 curvas.
- **Plano:** "Ver plano" devolveu o `EXPLAIN` do MySQL (tabela) e do Postgres (árvore de texto), sem executar a consulta.
- **"Testar conexão"** no Postgres só confere o endereço (a própria tela avisa que a senha só é conferida quando a IDE
  conecta); a senha foi provada pela consulta.
- **Host:** o diálogo nativo "Selecionar pasta do projeto" devolveu `null` ao cancelar e, ao escolher uma pasta, o projeto
  autorizado com o id da cópia e o id do recente; `list_recent_projects` e `open_recent_project` funcionaram, e um id
  inexistente devolveu erro. O arquivo de recentes do usuário foi restaurado byte a byte ao fim (hash conferido).

Na mesma noite, contra MariaDB 11, MySQL 8.4 e Postgres, também no app:

- **MariaDB:** cadastro, árvore com as 2 tabelas e consulta (3 linhas), como no MySQL.
- **SSL ligado:** o MySQL 8.4 (que gera certificado próprio) conectou com "Exigir conexão segura" marcado e consultou normalmente.
  No Postgres sem SSL no servidor, a conexão com SSL falhou com "Erro do banco: SSL connection requested. No SSL enabled
  connection from this host is configured." e o botão "Tentar de novo", sem derrubar a tela.
- **Usuário sem permissão de leitura** (existe, mas sem acesso ao banco `loja`), no MySQL e no MariaDB: a árvore fica sem tabelas
  e a Estrutura mostra "Erro do banco: Access denied for user 'semleitura'@'%' to database 'loja'" com "Tentar de novo".

Não coberto: SSL contra um certificado em que o cliente não confia (só o autoassinado do MySQL foi visto) e SSL no Postgres
contra um servidor que o aceite.

### Capturas

![formulário do painel de conexão](evidencias/depois-conexao-formulario-800.jpg)

Vista num harness temporário com motor simulado, na janela de 800 px do painel de pré-visualização. As capturas de
"Testar conexão", da árvore e do diagrama sobre pontos não ficam no repositório: mostravam o endereço de um servidor real
usado na conferência.

## 10. Pendências e próximos passos

1. ~~Editor SQL com realce e autocompletar~~: entregue (seção 4), com SBOM e licenças regenerados.
2. ~~Validar com servidores reais~~: SQL Server (2026-12-06), PostgreSQL, MySQL, MariaDB, SSL e usuário sem leitura (2026-12-07, no
   app Tauri).
3. **Passada com o NVDA** no painel lateral e nas abas: a revisão por árvore de acessibilidade e axe foi feita (seção 9.1), mas
   não substitui a fala real. Ouvir como o NVDA lê os itens da árvore, agora com o apoio no nome.
4. **Os outros módulos** no mesmo padrão, na ordem de ganho: Conhecimento, Regras e assistentes, Arquitetura, Gestão. Cada um
   decide sua lista lateral, abas e painel; o `Workspace` já cobre os três.
5. **Project Brain visual e editor visual de agentes**: só depois de os modelos de dados estarem estáveis; ver seção 4.
6. **Lacunas do motor** da seção 7, cada uma com decisão do dono antes de aparecer na tela.
7. **Posicionar o mapa à mão** para esquemas grandes (já no roadmap).

## Verificação final

Rodada em 2026-12-05 em `desktop/ui`, sobre o working tree desta entrega:

| Checagem | Resultado |
| --- | --- |
| `tsc --noEmit` | sem erros |
| `eslint .` | sem avisos nem erros (inclui as fronteiras entre fatias) |
| `prettier --check src` | tudo formatado |
| `vitest run` | 201 arquivos, 1842 testes, todos passando (com o editor CodeMirror, o painel de conexão, a árvore e o canvas) |
| `dotnet test` (banco) | 47 testes passando (`DatabaseSecretsTests` e `DatabaseServiceTests`), incluindo a ida e volta pelo cofre DPAPI de verdade |
| `vite build` | build de produção concluído (só o aviso de chunk acima de 500 kB, que já existia) |
| `generate_sbom.py --check` | inventário em dia com os lockfiles; `--policy` sem componente novo em revisão ou proibido |

Não foram rodados: o host Tauri real e a suíte inteira do motor (só os testes de banco); as capturas usaram o motor simulado. A correção da chave da senha só vale com o motor recompilado.
