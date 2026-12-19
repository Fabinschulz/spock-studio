namespace Mariliz.Application.Quality;

/// <summary>Os juízes que decidem sobre as regras de cada dimensão (ver <see cref="ReviewJudges"/>).</summary>
public static class JudgeIds
{
    public const string Security = "security";
    public const string Architecture = "architecture";
    public const string CodeQuality = "code-quality";
    public const string Regression = "regression";
    public const string Requirements = "requirements";
    public const string Dependency = "dependency";
    public const string Model = "model-review";
    public const string Execution = "execution";
    public const string Supply = "dependency-vulnerabilities";
    public const string Final = "final-delivery";
    public const string Interface = "interface";
}

/// <summary>
/// Uma regra de revisão: o que ela procura, o quanto o motor consegue provar e quem julga o resultado. É o embrião do modelo de
/// regras da Q4; o texto de cada achado vem daqui, escrito por quem mantém o motor, nunca por um modelo.
/// </summary>
public sealed record ReviewRule(
    string Id,
    string Title,
    string Category,
    string Severity,
    string Confidence,
    string Judge,
    string Expected,
    string Suggestion);

public static class ReviewRules
{
    public const string SecretProvider = "QR-SEC-001";
    public const string SecretGeneric = "QR-SEC-002";
    public const string SensitiveFile = "QR-SEC-003";
    public const string GeneratedArtifact = "QR-GIT-001";
    public const string TlsDisabled = "QR-SEC-004";
    public const string SqlConcatenation = "QR-SEC-005";
    public const string DynamicExecution = "QR-SEC-006";
    public const string ConflictMarker = "QR-BUG-001";
    public const string EmptyCatch = "QR-REL-001";
    public const string AsyncVoid = "QR-REL-002";
    public const string TestFileDeleted = "QR-REG-001";
    public const string TestsRemoved = "QR-REG-002";
    public const string TestSkipped = "QR-REG-003";
    public const string ManifestWithoutLock = "QR-CMP-001";
    public const string Architecture = "QR-ARC-001";
    public const string HarnessFileChanged = "QR-SCP-001";
    public const string ModelFinding = "QR-MOD-001";
    public const string Conformance = "QR-CNF-001";
    public const string RequirementNotMet = "QR-REQ-001";
    public const string GateFailed = "QR-GATE-001";
    public const string VulnerableDependency = "QR-DEP-001";
    public const string UiKitNotUsed = "QR-UI-001";
    public const string RawHtmlElement = "QR-UI-002";
    public const string UiWithoutProvider = "QR-UI-003";
    public const string UiWithoutAccessibilityTest = "QR-UI-004";
    public const string UiOffDecidedPattern = "QR-UI-005";
    public const string UiListWithoutDecidedParts = "QR-UI-006";
    public const string StructureFlatFolder = "QR-UI-007";
    public const string StructureServiceEffect = "QR-UI-008";
    public const string StructureCrossFeatureImport = "QR-UI-009";
    public const string StructureDuplicatedHelper = "QR-UI-010";

    public static readonly IReadOnlyList<ReviewRule> All =
    [
        new(SecretProvider, "Credencial de um provedor no código alterado", FindingCategories.Security, QualitySeverities.Critical, FindingConfidences.Confirmed, JudgeIds.Security,
            "Credenciais ficam fora do código, no cofre ou em variável de ambiente.", "Revogue a credencial agora, remova-a do código e do histórico do git e use o cofre ou uma variável de ambiente."),
        new(SecretGeneric, "Possível segredo atribuído no código alterado", FindingCategories.Security, QualitySeverities.High, FindingConfidences.Heuristic, JudgeIds.Security,
            "Valores secretos não são escritos no código.", "Confira se o valor é real; se for, tire-o do código e rotacione-o."),
        new(SensitiveFile, "Arquivo que costuma guardar segredo entrou na alteração", FindingCategories.Security, QualitySeverities.High, FindingConfidences.Confirmed, JudgeIds.Security,
            "Arquivos de credencial e de chave ficam fora do repositório.", "Tire o arquivo do commit, proteja-o no .gitignore e rotacione o que ele continha."),
        // Pasta de build, dependência instalada ou cache que entrou na alteração: o motor prova pelo caminho e pelo arquivo da stack ao lado.
        new(GeneratedArtifact, "Arquivo gerado ou dependência instalada entrou na alteração", FindingCategories.Maintainability, QualitySeverities.High, FindingConfidences.Confirmed, JudgeIds.CodeQuality,
            "Saída de build, dependências instaladas e caches (bin, obj, node_modules, dist, coverage) ficam fora do repositório.", "Tire o caminho do índice sem apagá-lo do disco (git rm -r --cached) e proteja-o no .gitignore; o Spock mostra as regras que faltam em Configurar."),
        new(TlsDisabled, "Verificação de certificado desligada", FindingCategories.Security, QualitySeverities.High, FindingConfidences.Heuristic, JudgeIds.Security,
            "A conexão confere o certificado do servidor.", "Mantenha a verificação ligada; para um certificado interno, confie na autoridade certificadora em vez de aceitar qualquer um."),
        new(SqlConcatenation, "Consulta SQL montada por concatenação", FindingCategories.Security, QualitySeverities.Medium, FindingConfidences.Hypothesis, JudgeIds.Security,
            "Valores entram na consulta por parâmetro.", "Use parâmetros da biblioteca de dados; só o fluxo do valor até aqui mostra se há risco de injeção."),
        new(DynamicExecution, "Execução dinâmica de código ou HTML", FindingCategories.Security, QualitySeverities.Medium, FindingConfidences.Hypothesis, JudgeIds.Security,
            "O que o usuário controla nunca é executado como código nem inserido como HTML sem tratamento.", "Troque por uma API sem interpretação ou trate a entrada; só o fluxo do valor mostra se há risco."),
        new(ConflictMarker, "Conflito de merge não resolvido", FindingCategories.Bug, QualitySeverities.High, FindingConfidences.Confirmed, JudgeIds.CodeQuality,
            "O código não contém marcadores de conflito.", "Resolva o conflito, escolhendo o trecho certo de cada lado, e remova os marcadores."),
        new(EmptyCatch, "Erro engolido por um tratamento vazio", FindingCategories.Reliability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.CodeQuality,
            "Uma falha é tratada, registrada ou repassada, não descartada em silêncio.", "Trate o erro, registre-o ou deixe-o subir; se ignorar é intencional, diga o porquê num comentário."),
        new(AsyncVoid, "Método async void", FindingCategories.Reliability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.CodeQuality,
            "Métodos assíncronos devolvem Task para que o chamador espere e receba a exceção.", "Devolva Task; async void só serve para manipulador de evento."),
        new(TestFileDeleted, "Arquivo de teste removido", FindingCategories.Reliability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Regression,
            "Uma alteração mantém ou amplia a proteção dos testes.", "Confirme que os casos foram movidos ou ficaram obsoletos; se não, restaure o arquivo."),
        new(TestsRemoved, "Casos de teste removidos", FindingCategories.Reliability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Regression,
            "Uma alteração não tira mais casos de teste do que acrescenta sem uma razão.", "Confirme que os casos removidos testavam um comportamento que deixou de existir; senão, restaure-os."),
        new(TestSkipped, "Teste desligado na alteração", FindingCategories.Reliability, QualitySeverities.Medium, FindingConfidences.Confirmed, JudgeIds.Regression,
            "Os testes rodam; um teste desligado precisa de uma razão e de um prazo.", "Reative o teste ou corrija a causa; um teste ignorado não protege nada."),
        new(ManifestWithoutLock, "Dependência alterada sem o arquivo de bloqueio", FindingCategories.Compatibility, QualitySeverities.Low, FindingConfidences.Heuristic, JudgeIds.Regression,
            "A alteração de dependências leva o arquivo de bloqueio junto, para a instalação ser a mesma em todo lugar.", "Rode a instalação do gerenciador de pacotes e inclua o arquivo de bloqueio na alteração."),
        new(Architecture, "Achado da análise de arquitetura num arquivo alterado", FindingCategories.Architecture, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Architecture,
            "O código segue a direção das camadas e as convenções do projeto.", "Veja o achado na tela de Arquitetura; a análise lê o projeto inteiro e não separa o que já existia antes da alteração."),
        new(HarnessFileChanged, "Arquivo do Harness do Spock foi alterado", FindingCategories.Maintainability, QualitySeverities.Informational, FindingConfidences.Heuristic, JudgeIds.CodeQuality,
            "Agentes, regras e hooks mudam pelo plano do Harness, com diff e aprovação.", "Se a mudança foi à mão, confira que é intencional; o Spock a mostrará como modificada no estado do Harness."),
        // O modelo só propõe: o achado vale com arquivo, linha e trecho que existem no diff, e é sempre hipótese, nunca bloqueia.
        new(ModelFinding, "Possível defeito apontado pelo modelo de IA", FindingCategories.Bug, QualitySeverities.Medium, FindingConfidences.Hypothesis, JudgeIds.Model,
            "A alteração faz o que pretende, sem os defeitos que um revisor atento acharia.", "Confira o trecho: o modelo pode ter razão ou ter errado; só uma pessoa sabe."),
        // Mede aderência às regras, não a qualidade delas; a citação da regra e da linha é conferida pelo motor, e o achado nunca bloqueia, nem se o projeto pedir (RuleResolver).
        new(Conformance, "Possível quebra de uma regra do Harness ou do projeto, apontada pelo modelo de IA", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Hypothesis, JudgeIds.Model,
            "A alteração segue as regras e skills que o Harness gravou neste projeto e as regras que o projeto declarou.", "Confira a regra citada e a linha: o modelo pode ter lido errado. Se a regra é que está ruim, mude a regra pelo plano do Harness, não a alteração."),
        new(RequirementNotMet, "Critério de aceite sem evidência de que foi atendido", FindingCategories.RequirementCompliance, QualitySeverities.Medium, FindingConfidences.Hypothesis, JudgeIds.Requirements,
            "A alteração atende cada critério de aceite da atividade, e dá para apontar onde.", "Confira o critério na alteração; se faltar, implemente, e se já estiver atendido, aponte onde."),
        // Um comando que o próprio projeto define e a pessoa autorizou: se falha, é um fato, não uma opinião.
        new(GateFailed, "Verificação do projeto falhou", FindingCategories.Reliability, QualitySeverities.High, FindingConfidences.Confirmed, JudgeIds.Execution,
            "Build, testes e lint do projeto passam com a alteração.", "Veja o fim da saída da verificação e corrija a causa; rode de novo para conferir."),
        // Um fato da base pública (a versão está listada como afetada), não do uso: o Spock não sabe se o código chama o trecho vulnerável.
        new(VulnerableDependency, "Dependência com vulnerabilidade conhecida", FindingCategories.Security, QualitySeverities.High, FindingConfidences.Heuristic, JudgeIds.Supply,
            "As dependências acrescentadas ou alteradas não têm vulnerabilidade conhecida na versão declarada.", "Atualize o pacote para uma versão sem a vulnerabilidade, ou aceite o risco com justificativa se o código não alcança o trecho afetado."),
        // As quatro só existem quando o projeto decidiu o design system (.spock/arquitetura/interface.json). Padrão no diff, não a tela renderizada: pedem conferência, não bloqueiam.
        new(UiKitNotUsed, "Tela nova sem o design system decidido para o projeto", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "As telas usam os componentes do design system que o projeto decidiu.", "Monte a tela com os componentes do kit (importados de @mariliz/ui-kit) em vez de HTML e CSS próprios; se a tela não precisa do kit, diga por quê."),
        new(RawHtmlElement, "Elemento HTML cru de formulário ou tabela numa tela", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "Botão, campo, seleção, área de texto e tabela vêm do design system, com tema, foco e rótulos prontos.", "Troque pelo componente do kit (Button, TextFormField, SelectFormField, DataGrid...) ou, se for um componente do próprio projeto que embrulha o elemento, confira que ele usa o kit por dentro."),
        new(UiWithoutProvider, "Raiz do app montada sem o Provider do design system", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "O app é envolvido uma vez pelo Provider do kit, que aplica o tema e o CssBaseline.", "Envolva a raiz do app no Provider de @mariliz/ui-kit (com o tema que liga as rotas, se houver roteador)."),
        new(UiWithoutAccessibilityTest, "Tela nova sem teste de acessibilidade", FindingCategories.Reliability, QualitySeverities.Low, FindingConfidences.Heuristic, JudgeIds.Interface,
            "Cada tela nova vem com um teste de acessibilidade (axe), para o requisito de acessibilidade ter prova.", "Acrescente um teste da tela com Testing Library e axe (por exemplo, o auxiliar src/test/axe.ts do esqueleto) que verifique que não há violações."),
        // As duas só existem quando o projeto tem a análise do formato da interface gravada (.spock/arquitetura/interface.json, campo "layout"). Pedem conferência, não bloqueiam.
        new(UiOffDecidedPattern, "Tela nova foge do padrão de interação decidido para o recurso", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "Criar, editar e apagar seguem o padrão decidido para o recurso (janela, gaveta, página ou cartão; apagar com confirmação).", "Implemente a tela no padrão decidido ou registre no desenho, com o motivo, a escolha diferente (campo interfaceLayout da arquitetura ou layout.declared em interface.json)."),
        new(UiListWithoutDecidedParts, "Lista nova sem o formulário de filtros ou a paginação decididos", FindingCategories.Maintainability, QualitySeverities.Low, FindingConfidences.Heuristic, JudgeIds.Interface,
            "A lista do recurso traz o formulário de filtros e a paginação que o desenho decidiu, com estados de carga, vazio e erro.", "Acrescente o formulário de filtros (com o estado na URL) e a paginação decididos para o recurso, ou registre no desenho por que a lista não os precisa."),
        // As quatro só existem quando o desenho gravou a estrutura de pastas do código por feature (layout.codeStructure em interface.json). Padrão no caminho e no diff: pedem conferência, não bloqueiam.
        new(StructureFlatFolder, "Pasta de feature mistura a tela e a chamada de API, sem a camada de service", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "Cada domínio tem a pasta da tela, com o que é só dela, e uma pasta service/ com um arquivo por responsabilidade (api, keys, queries, schemas e índice).", "Mova a chamada de API, as chaves, os hooks de consulta e os schemas para features/<domínio>/service/ e deixe na pasta da tela só a página, o formulário, as colunas, os hooks e os diálogos dela."),
        new(StructureServiceEffect, "Service com efeito de interface (toast, navegação ou componente)", FindingCategories.Maintainability, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "O service é puro: a chamada e a mutation só falam com a API e invalidam as chaves; o efeito de interface fica no container da tela.", "Tire o toast, a navegação ou o componente do service e faça a tela reagir ao resultado da mutation (onSuccess e onError no container)."),
        new(StructureCrossFeatureImport, "Feature importa arquivo interno de outra feature", FindingCategories.Architecture, QualitySeverities.Medium, FindingConfidences.Heuristic, JudgeIds.Interface,
            "Uma feature nunca importa arquivo interno de outra, e shared nunca importa de features; o reuso passa por shared.", "Suba para shared o que as duas features usam (uma cópia só) e importe de lá; se shared precisava da feature, inverta a dependência."),
        new(StructureDuplicatedHelper, "Função, schema ou componente repetido entre features", FindingCategories.Maintainability, QualitySeverities.Low, FindingConfidences.Heuristic, JudgeIds.Interface,
            "O que duas ou mais features usam vive em shared, uma vez só; ao subir, a duplicação some.", "Promova a função, o schema ou o componente para shared, apague as cópias e importe do barrel; se as regras são diferentes, dê nomes diferentes.")
    ];

    public static ReviewRule Find(string id) => All.First(rule => rule.Id == id);
}
