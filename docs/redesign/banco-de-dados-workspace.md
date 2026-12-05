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
- O motor .NET não foi tocado. Tudo o que o pedido listava e o motor não sabe fazer está na seção 7 como lacuna, não como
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
│ ● loja       │ [Declarado] [Senha no cofre] [Pronto para a IDE]                  │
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
| Editor de SQL | **CodeMirror 6** (`@codemirror/lang-sql`) quando entrar; hoje há uma `textarea` atrás de `SqlEditor` | Não escrever editor do zero. CodeMirror é modular (só entra o que se importa), mantido, MIT, acessível por teclado, sem Worker nem carregador especial, funciona em Vite e em WebView do Tauri, e aceita autocompletar a partir do esquema real que a tela já lê. O peso final precisa ser medido ao instalar. Monaco é maior, exige workers e tem tema próprio difícil de ligar aos tokens. **Não entrou agora** porque toda dependência nova passa por SBOM e política de licenças (`docs/compliance`), com CI ainda vermelho nessas frentes, e merece PR próprio; a troca é um arquivo (`sql-editor.tsx`), com a mesma interface (valor, mudança, executar). |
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

## 10. Pendências e próximos passos

1. **Editor SQL com realce e autocompletar** (CodeMirror 6): um PR próprio, com SBOM e política de licenças, alimentando o
   autocompletar com o esquema que `readDatabaseSchema` já traz.
2. **Validar com servidores reais** de Postgres, MySQL/MariaDB e SQL Server (pendência já registrada no roadmap).
3. **Revisão com leitor de tela** (NVDA) do painel lateral e das abas, que o axe não substitui.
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
| `vitest run` | 196 arquivos, 1794 testes, todos passando |
| `vite build` | build de produção concluído (só o aviso de chunk acima de 500 kB, que já existia) |

Não foram rodados nesta entrega: o motor .NET e o host Tauri reais (as capturas usaram o motor simulado) e a suíte do motor.
