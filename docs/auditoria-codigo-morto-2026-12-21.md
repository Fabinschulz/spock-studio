# Varredura de código morto e depreciado (2026-12-21)

Base: `master` em `be73550a` (PR #923 mergeado). Escopo: motor C# (`runtime/`), inteligência Python (`intelligence/`),
interface (`desktop/ui`), host Tauri e launcher (`desktop/host`, `desktop/launcher`), scripts, CI, contratos, docs e configuração.
Sem PR aberto nem outra sessão mexendo no código no momento da varredura. A rodada anterior (2026-12-17, em
`docs/universal-intelligence/auditoria-2026-12-17-plataforma.md`) já tinha limpado o grosso; esta confirma o que sobrou.

## Como foi medido

| Área | Ferramenta | O que acusou |
| --- | --- | --- |
| C# | Roslyn com IDE0051, IDE0052, IDE0059, IDE0060, IDE0005, CA1823, CS9113 (`.editorconfig` e `GenerateDocumentationFile` temporários, não versionados) | 5 membros privados, 12 atribuições, 20 parâmetros, 241 `using`, 2 parâmetros de construtor primário |
| C# | Varredura própria de símbolos públicos e internos com no máximo uma ocorrência em produção, contra todas as linguagens | 25 nomes; todos conferidos à mão |
| UI | `knip`, `tsc --noUnusedLocals --noUnusedParameters` | 1 arquivo, 564 exports, 198 tipos, 1 parâmetro |
| Python | `vulture` (confiança 60), `ruff` com F401, F841, F811, ARG | só código usado por teste ou assinatura de callback, mais 2 parâmetros |
| Host | `cargo check --tests` em `desktop/host` e `desktop/launcher` | zero avisos; os 16 comandos Tauri têm chamador na UI |
| Contratos, scripts, CI, dependências | leitura dirigida com busca em todo o repositório | nenhum órfão comprovado |

## Removido nesta rodada

Cada item tem evidência de zero leitura em motor, testes, UI, Python, JSON e fixtures.

**Motor C# (2 commits)**

- Campos privados nunca lidos: `PdfTextReader.PatternTimeout`, `DesignThemeTools.PreviewTokens`, `PipelineCatalog.High`, `InterfaceDetectors.MaxExcerpt`.
- `GitChangeReader.RemoteDefaultAsync`: sem chamador em produção nem em teste.
- Locais sem leitura (`integrationId`, `resource`) nos cinco blocos `ProjectAudit.*`.
- Parâmetros privados que nenhum corpo lê: `VersionPolicy.Alternatives`, `ContextEngine.HistoryAsync`, `InterfaceLayoutAnalyzer.Navigation`,
  `AiEnvironmentDetector.Detect`, `NodeDetector.DetectNodeTooling`, `LessonService.RequireProof`, `IdeDiagnosticsService.Diagnose`,
  `PublicationComposer.Summary`, `ScaffoldLayout.LayoutTest`, `ScaffoldPlan.AddFrontend` e `AddTests`.
- `PipelineCycle`: os parâmetros `store` e `clock` do construtor eram ignorados (nove testes e o `Program.cs` deixam de passá-los).
- Três auxiliares de teste sem uso (`GitIgnoreTests.Rules`, `KnowledgeProposeToolTests.Code`, `McpSearchTests.Send`).
- 241 `using` desnecessários em 222 arquivos (só a linha do `using` muda).

**Interface (1 commit)**

- 23 tipos exportados sem referência alguma: 12 inferidos de esquemas em `shared/schema` e 11 reexportações de tipos da biblioteca de componentes nos barrels de átomos e moléculas.
- `context-deliveries-section.module.scss` (nenhum importador; o componente usa outro estilo).
- `deliveryStage(task, ...)`: parâmetro não lido.
- `cursorHonestyLimits`: o único `@deprecated` do repositório; só o teste o chamava e a tela usa `honestyLimits`.
- Sete chaves de texto de rotinas (`routines.keepOpen`, `sectionTemplates`, `editorHint`, `savedHint`, `statsRuns`, `statsSuccess`, `statsFailed`) nas duas línguas. As irmãs `statsRunsLabel`, `statsSuccessLabel` e `statsFailedLabel` são usadas e ficam.

**Inteligência Python (1 commit)**

- `section` da função local `keep` em `contracts/investigation.py` e `state` de `_agent_call` em `workflows/investigation/nodes.py`.

## Mantido de propósito (parece morto, não é)

- Métodos de extensão que a busca por nome de classe não acha: `ProjectNaming`, `JsonFields`.
- Ganchos exercitados só por teste e que fazem parte de uma garantia testada: `MethodRoles.IsDeclared`, `AgentPolicyService.ProtectedPaths`, `HarnessComposition.IsJavascriptStack`, `IdeAdapterCatalog.HonestyLimits`, `ModelPrices.HasPrice`, `PipelineCatalog.ProducerOf`, `WorkspaceLifecycleService.AssessAsync`.
- `knowledge.reconcile` e `knowledge.revisions.monthly`: documentados como "sem consumidor" nas specs do Project Brain 2.0 e cobertos por teste; remover é decisão do dono.
- Vocabulários completos de constantes (`Pattern*` em `InterfaceLayoutRules` e `CodeStructure`, `CheckRefusals.NotDetected`, `MapConfidence.Extracted`, `ConversationTurnService.WorkContextId`): cada uma é um id do catálogo de referências ou um valor possível do contrato; tirar uma deixa um buraco na sequência sem ganho.
- Contratos e fixtures em `contracts/`: 226 arquivos sem o nome citado são carregados por enumeração de pasta (`IntelligenceContractTests`, `ProtocolContractTests`, `McpStructuredOutputTests`, `test_contracts.py`).
- Dependências: todo `PackageReference`, pacote Python e dependência npm tem uso; os casos sem `using` direto têm motivo no próprio `.csproj` (perfis do IAM Identity Center, pino de segurança, exclusão de licença) ou são peers de biblioteca.
- Host: capabilities `core:*`, ícones de origem e os 16 comandos Tauri estão todos em uso.
- Migrações com origem ainda possível (índices v5 a v10, instalações antigas, repositórios de pessoas): ver a lista abaixo.

## Dúvidas para o dono (não alteradas)

**Contratos e arquivos**

1. **Removido na segunda rodada.** `contracts/schemas/intelligence/ai.agent.result.v1.schema.json` e as duas fixtures dele: sem produtor nem consumidor em nenhuma linguagem (anotado como "contrato morto" em `docs/ai-engineering-platform/SPOCK_CURRENT_STATE.md`). O ADR 0001 ganhou a nota da remoção, sem mudar a decisão que registra.
2. `contracts/schemas/ai/workflow.failed.data.schema.json` e `workflow.resume.result.schema.json`: o evento existe, mas só há o schema, sem teste nem fixture.
3. **Removido na segunda rodada.** `intelligence/evaluations/poc/classify_new_edges_cs.py`: nenhum importador, teste ou doc (nem constava no `poc/README.md`).
4. **Mantido.** `intelligence/evaluations/index_scale.py`: CLI citada em docs do Project Brain como o medidor de escala do índice (`docs/project-brain/README.md` e `intelligence-2/01_CURRENT_STATE_AUDIT.md`); sair deixaria a medição registrada sem como ser repetida, e a frente de Project Brain 2.0 ainda mede escala.
5. `scripts/journey-from-idea.py`: funciona (os métodos de protocolo existem) mas nada o referencia.
6. Ícones `Square*Logo.png`, `StoreLogo.png`, `64x64.png` do host: saída padrão do `tauri icon`, formatos de loja que o alvo (NSIS e deb) não usa.
7. Ramo `.exe` inalcançável no passo de sidecar de `ci.yml`, entrada `pnpm-lock.yaml` em `desktop/ui/.prettierignore` e `runtime/publish-runtime/` no `.gitignore`: inócuos, mantidos por convenção.
8. **Removido na segunda rodada.** `MARILIZ_FETCH_PYTHON_EMBED` em `scripts/build-runtime.ps1`: apelido de `MARILIZ_FETCH_PYTHON`, sem uso em docs nem CI.

**Código usado só por teste**

9. Exports da interface exercitados só por teste. **Removidos na segunda rodada, junto com as asserções que só os exercitavam:** `askNextStep`, `nextSetupStep`, `planFileCount`, `totalsScenarioCount`, `stageTab` (e a tabela `STAGE_TAB`), `gatesDurationMs`, `callsLabel`, `runsLabel`. **Mantidos:** `computeLayout` (auxiliar de teste declarado como tal, usado por oito testes do layout do Brain), e `MIN_TEXT_RATIO`, `minAlpha` e `lightOverlay`, que sustentam os testes de contraste e de paridade do tema com os tokens (apagá-los tiraria uma garantia de acessibilidade, não código morto).
10. Campos de record C# escritos e nunca lidos, todos internos ou em memória: `PrConfirmation.IssuedAt`, `LlamaGpuDevice.FreeBytes`, `DiffLine.OldNumber`, `Context.ContextOmitted` (privado), `WireLaunch.StepTimeoutMs` (fio entre dois executáveis do mesmo build). Mudam construtores posicionais; ficam para um passo com decisão.
11. Campos persistidos e nunca lidos (`CheckAuthorization.AuthorizedBy`, `CheckEvidence.LogHash`) e cerca de 30 campos que a interface declara no esquema e nunca lê: tirar do motor quebra o parse e os registros em disco; o caminho seguro é primeiro torná-los opcionais na interface.
12. Classes CSS sem uso (`project-page.module.scss`, `integrations-page.module.scss`, `brain.module.scss`, `panels.module.scss` e outras): o arquivo é vivo, só há regras sem consumidor. O `brain.module.scss` tem `shape_*` e `line_*` que podem ser montados por texto.
13. `scripts/sentry-issues/test_sentry_issues.py` não roda no CI nem no `verify.py`. É lacuna de cobertura, não código morto.
14. Cerca de 560 exports de interface usados só no próprio arquivo e cerca de 180 reexportados em barrels de feature (`index.ts`): o `export` extra é superfície pública, não código morto; ver a regra de lint sugerida em 2026-12-17.

**Migrações e legado com origem ainda possível** (só saem com decisão de produto)

15. `HarnessNaming.Legacy` (`mariliz.yaml`, `mariliz.lock`, `.mariliz/`) em projetos de pessoas.
16. `ModelKeyring.MigrateLegacy` e `FileModelSettings`: chave de modelo guardada em arquivo por instalações antigas.
17. `LegacyData` e `RemoveInvestigationIndex` (apaga `investigation-index/` a cada partida).
18. `knowledge/store.py`: `drop_legacy` e o descarte de `edges` e `edges_compat` ao subir um índice de esquema 5 a 10.
19. `profile-store.ts`: chave `spock.onboarding` do `localStorage` da primeira versão.
20. `DeclarationEditor` e `DeclaredConfig`: campos que versões anteriores gravavam em `spock.yaml`.
21. `HarnessEvalService.RetiredJudgeId`, estado `legacy` de ambiente de tarefa sem `projectId` e campos "ausente em registros antigos" de `BootRecord`, `ContextDelivery`, `JournalAction` e outros.
22. `links.rs`: `#[allow(deprecated)]` em `app.shell().open`; a saída é migrar para o plugin opener do Tauri.

## Verificação

Suítes rodadas na branch, uma por vez: Python (`unittest discover`, 848 testes, 7 ignorados), `ruff check`, `dotnet build` da solução,
`dotnet test` da solução, `tsc`, ESLint, Prettier e `vitest` da interface (478 arquivos, 4.828 testes). O host Rust não foi alterado.
