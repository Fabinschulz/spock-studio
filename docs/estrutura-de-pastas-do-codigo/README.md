# Estrutura de pastas do código de interface

> O Spock decide, grava e cobra **como as pastas do código de interface se organizam**, junto do formato da interface
> ([analise-formato-interface](../analise-formato-interface/README.md)). Sem isso, o agente da IDE entrega o que for mais
> curto: uma pasta chata por área com 7 a 18 arquivos misturando tela, janela, formulário, lista, hook, chamada de API,
> schema e teste, sem camada de serviço e com o mesmo helper copiado em várias áreas.

## 1. O problema que apareceu na rodada real

Uma rodada real do Spock montou um painel React para um cliente. O contrato visual saiu bom (formato decidido, kit de
componentes), mas o código ficou assim:

- uma pasta por **área** (`src/pages/<area>/`) com todos os arquivos juntos, sem separar a tela da chamada de API;
- nenhuma pasta por **rota**, nenhuma camada de **service**, nenhum lugar para o que é de uma tela só;
- o mesmo helper e o mesmo schema repetidos em áreas diferentes, porque ninguém dizia quando promover algo para um lugar
  comum.

Nada do que o Spock grava (`interface.json`, regra do Harness, briefing, esqueleto, juízes) dizia como organizar pastas.
O agente não errou uma regra: **não havia regra**.

## 2. A decisão: pasta por feature, service por domínio

A estrutura recomendada (padrões `REF-R22` a `REF-R26` do catálogo, a partir do frontend de exemplo `EMP-FE`):

```text
src/
  features/
    <domínio>/                    área do projeto; sem área, o próprio recurso é o domínio
      <rota>/                     uma pasta por tela (ou a própria pasta do domínio, quando é a única)
        index.tsx                 a página (index.vue no Vue)
        <rota>-form.tsx           só o que é desta tela: formulário, filtros, colunas, janela, hook use-*.ts
        <rota>-form-schema.ts
        components/               subcomponente com subpasta própria
      service/                    uma responsabilidade por arquivo
        <recurso>-response-schema.ts
        <recurso>-request-schema.ts
        <recurso>-api.ts          chama o http e valida a resposta
        <recurso>-keys.ts         chaves do cache
        <recurso>-queries.ts      hooks de consulta e MUTATION PURA
        index.ts                  barrel
  shared/
    api/  schema/  hooks/  utils/  components/  context/  layout/   por responsabilidade, cada uma com barrel
  app/                            App.tsx, rotas e o que monta o app, com os testes ao lado
  test/                           testes transversais (arquitetura, segurança, acessibilidade) e auxiliares
    architecture.test.ts          teste de arquitetura gerado no esqueleto
  main.tsx                        o ponto de entrada: com os *.d.ts, o único arquivo na raiz de src/
```

Regras que acompanham a estrutura (todas gravadas em `layout.codeStructure.rules`):

| Regra | Valor | Padrão |
| --- | --- | --- |
| O que é de uma tela fica na pasta da tela | sempre | `REF-R22` |
| Mutation pura: sem toast, navegação nem JSX; quem chama decide o efeito | sempre | `REF-R23` |
| Só o service chama a API; a resposta é validada por schema | sempre | `REF-R23` |
| Componente local fica ao lado da tela; vai para `shared/` só com 2 ou mais usos | `sharedMinUses = 2` | `REF-R24` |
| `shared/` por responsabilidade, com barrel | sempre | `REF-R25` |
| Sem duplicação: um helper, um schema, um componente | sempre | `REF-R26` |
| Uma feature não importa arquivo interno de outra; `shared/` não importa de feature | sempre | `REF-R22` |

Next e Vue seguem a mesma ideia com os nomes do framework (`app/**/page.tsx` fino que reexporta a página da feature;
`index.vue` e `composables/`). A recomendação do framework vem dos sinais do projeto (pilha do desenho e `package.json`).

## 3. Onde fica registrado

`.spock/arquitetura/interface.json`, chave `layout.codeStructure` (no mesmo arquivo do formato da interface):

- `style`: `feature-folders` (padrão) ou `by-type` (só com motivo, para projeto existente que já se organiza por tipo);
- `framework`, `sourceRoot`, `featuresFolder`, `screenFile`, `hooksFolder`;
- `features[]`: cada domínio com a pasta, a pasta do service e as telas (recurso e caminho);
- `serviceFiles`, `sharedFolders`, `rules`, `architectureTest`, `reason` e `origin` (`recommended` ou `declared`).

A análise roda no mesmo momento do formato da interface (ao gerar e ao revisar o desenho). Quem corrige a recomendação
usa `interfaceLayout.structure` com o `reason` (pelo agente) ou `layout.declared.structure` (à mão); sem motivo, a
recomendação fica e a divergência é listada.

## 4. Quem segue a decisão

| Consumidor | O que faz |
| --- | --- |
| **Da ideia ao projeto** (tela) | O bloco "Formato da interface" mostra o estilo, o framework, o motivo e as pastas por domínio; a pessoa aprova junto do desenho |
| **Harness** | A regra de React ganha a seção "Code structure (decided with the interface layout)": onde a tela e o service moram, mutation pura, `shared/` só com 2 usos, remover duplicação, sem import entre features |
| **Briefing da tarefa** | Uma restrição em português diz onde a tela da tarefa e o service do domínio ficam, as regras de service e `shared/`, e que `src/test/architecture.test.ts` tem de continuar verde |
| **Esqueleto do projeto** | Gera `src/features/home/index.tsx`, um exemplo completo de service no primeiro domínio (6 arquivos), os barrels de `shared/schema`, `shared/utils` e `shared/hooks` e o `src/test/architecture.test.ts`; 3 conferências novas (`structure-barrels`, `structure-test`, `structure-service`) |
| **Revisão de código** | `QR-UI-007` a `QR-UI-010` (seção 5) |
| **Teste de arquitetura gerado** | `src/test/architecture.test.ts` varre os arquivos com `import.meta.glob` e falha se uma feature importar outra, se `shared/` importar feature, se algo fora do service chamar a API, se o service tiver nome fora do padrão, JSX ou efeito de UI, se uma pasta de `shared/` não tiver barrel ou se o mesmo nome for exportado em duas features |

## 5. Juízes

| Regra | O que aponta |
| --- | --- |
| `QR-UI-007` | Pasta de feature com tela e chamada de API (ou arquivo de service) lado a lado, sem a pasta `service/` |
| `QR-UI-008` | Arquivo do service com toast, navegação ou outro efeito de UI, ou arquivo de componente (`.tsx`, `.vue`) dentro do service |
| `QR-UI-009` | Feature que importa de outra feature, ou `shared/` que importa de feature |
| `QR-UI-010` | O mesmo nome exportado em duas features (ou numa feature e em `shared/`): promover para `shared/` e apagar a cópia |

Todas são **heurísticas** (pedem conferência, nunca bloqueiam sozinhas, como as demais `QR-UI-*`) e só existem quando
`interface.json` traz `codeStructure` com o estilo `feature-folders`. Projeto aprovado antes desta mudança, ou com o estilo
`by-type` declarado, não é cobrado.

### Onde os arquivos e os testes ficam (`REF-R27`)

A regra: teste ao lado da unidade que testa e com o nome dela; teste transversal (arquitetura, segurança, acessibilidade) em
`src/test/`; a casca em `src/app/`, com `src/main.tsx` como única entrada na raiz; nenhum arquivo com nome de rodada, ajuste
ou ticket; uma responsabilidade por arquivo. Esqueleto, teste de arquitetura gerado, Harness, briefing, pedido ao agente e
juízes dizem a mesma coisa (`SourceLayoutRules`).

| Regra | O que aponta |
| --- | --- |
| `QR-UI-021` | Teste na raiz de `src/` ou sem a unidade ao lado fora de `src/test/`; no React, arquivo novo na raiz que não é a entrada |
| `QR-UI-022` | Arquivo novo com nome de rodada de trabalho ou de ticket |
| `QR-UI-023` | Arquivo novo com mais de 250 linhas, para conferir se junta responsabilidades |

Valem para qualquer estilo de pasta gravado em `interface.json`, só para arquivo novo ou renomeado dentro de `src/`.

## 6. Limites conhecidos

- O **esqueleto só gera React com Vite**. Para Next e Vue a decisão é gravada e vai para o briefing e para a revisão, mas
  nenhum arquivo é criado.
- A regra do **Harness só existe para o perfil React** (Next usa o mesmo perfil; Vue ainda não tem perfil de Harness).
- Os juízes leem o **diff** (linhas adicionadas): mexer num arquivo antigo sem tocar na linha que quebra a regra não gera
  achado. O teste de arquitetura do esqueleto varre o projeto inteiro, por isso é a rede mais forte.
- `QR-UI-010` compara nomes exportados (6 letras ou mais, com uma lista de nomes genéricos ignorados). Não compara o
  corpo: um nome igual com código diferente também é apontado, para a pessoa decidir.
- `shared/layout` ficou com esse nome (a referência o chama de `shell`).
- Projetos antigos sem `codeStructure`: o Harness e o briefing mostram a estrutura recomendada de agora, avisando que ela
  ainda não foi gravada.

## 7. Como foi provado

Ver a linha desta entrega em [../ROADMAP.md](../ROADMAP.md).
