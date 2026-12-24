using System.Text;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Ideas;

// O formato de cada etapa é um só: o modelo (modo Chave) e o agente da sessão (modo Sessão) escrevem o mesmo JSON, e as
// mesmas verificações conferem os dois.
internal static class IdeaFormats
{
    public const string Specification = """
        {"title": "nome curto", "problem": "o problema em duas frases", "users": ["quem usa"], "goals": ["resultado esperado"],
         "requirements": [{"id": "REQ-01", "text": "Quando ..., o sistema deve ...", "priority": "must|should|could"}],
         "nonFunctional": [{"id": "NFR-01", "text": "O sistema deve ..."}], "outOfScope": ["..."], "openQuestions": ["..."]}
        """;

    public const string SpecificationRules = """
        De 3 a 30 requisitos, ids únicos em sequência. Cada requisito diz o que o sistema deve fazer (use a palavra "deve"),
        no estilo EARS ("Quando <gatilho>, o sistema deve <resposta>"). Ao menos um requisito é must. Ao menos um requisito
        não funcional (desempenho, segurança, disponibilidade, custo, operação): a escolha da stack depende deles. Com interface para pessoas,
        inclua o de qualidade de produto (responsivo, acessível por teclado, contraste): a arquitetura o liga ao design system.
        A identidade visual e o design system são decisão da arquitetura: não os deixe em "openQuestions".
        """;

    public const string Architecture = """
        {"style": "estilo (ex.: monólito modular)", "summary": "visão geral em até quatro frases",
         "components": [{"id": "CMP-01", "name": "...", "responsibility": "...", "requirements": ["REQ-01"]}],
         "factors": [{"id": "F1", "criterion": "10.4-conhecimento-da-equipe", "fact": "o fato do projeto", "favors": ".NET"}],
         "stack": [{"area": "backend|frontend|dados|infra|outro", "choice": "tecnologia", "reason": "por que ela",
                    "question": "10.4", "option": ".NET", "factors": ["F1"], "requirements": ["NFR-01"],
                    "alternatives": [{"choice": "o que foi descartado", "whyNot": "por quê"}], "tradeoffs": "o que se aceita perder",
                    "exception": "só quando a opção vai contra os fatores ou desempata"}],
         "designSystem": {"choice": "@mariliz/ui-kit|outra identidade|nenhum", "identity": "só com outra identidade: qual", "reason": "por que",
                          "requirements": ["NFR-02"], "verification": "como se prova (ex.: teste de acessibilidade nas telas)"},
         "interfaceLayout": {"kind": "spa|site|hybrid", "navigation": "top-bar|sidebar", "structure": "feature-folders|by-type", "reason": "só se difere da recomendação do escopo: por quê",
                             "resources": [{"name": "Recurso", "label": "nome na tela", "covers": ["só em tela pedida que reúne recursos"], "create": "modal|drawer|page|card", "edit": "modal|drawer|page|card", "detail": "drawer|page"}]},
         "data": ["entidade e onde fica"], "integrations": ["sistema externo e para quê"],
         "risks": [{"text": "risco", "mitigation": "como reduzir"}], "decisions": [{"title": "...", "choice": "...", "reason": "..."}]}
        """;

    public const string ArchitectureRules = """
        Cite em cada componente só ids da especificação: requisitos (REQ-01) ou não funcionais (NFR-01). Todo requisito must precisa de um componente responsável.
        Prefira a solução mais simples que atende aos requisitos.
        Com escopo declarado, o Spock cria o projeto a partir da stack, e ele cria API .NET e frontend React com Vite: não escolha outra linguagem ou
        framework para a parte a criar. Biblioteca e ferramenta (cliente HTTP, testes, geração de tipos) são escolhas à parte, escritas pelo nome do pacote.
        Escolha a stack pelos critérios do §10 do catálogo da Organização, listados abaixo: cada fator (F1, F2...) é um fato
        do projeto, tirado da ideia ou da especificação, que cita um critério e diz a opção que ele favorece. O backend responde
        à pergunta 10.4 e o frontend à 10.1, com "question", "option" e os fatores (crie fatores próprios para a 10.1, além dos da 10.4,
        e cite-os na escolha do frontend; um fator de uma pergunta não vale para a outra); outras áreas citam a pergunta do §10 que
        se aplica ou os requisitos (REQ, NFR) que a escolha atende. A opção é a que os fatores citados favorecem, e cada critério
        conta uma vez, mesmo citado em dois fatores; se a opção for outra, ou se houver empate, escreva a exceção. Não recomende .NET por padrão: liste os fatores e mostre qual opção eles
        favorecem. Toda escolha diz o que descartou, por quê, e o trade-off que aceita. Não invente fato que a ideia não traz:
        o que faltar vira pergunta em aberto.
        Com interface web na stack, "designSystem" é obrigatório e decide a identidade visual: para React da organização a opção recomendada é
        o @mariliz/ui-kit (MUI, tema claro e escuro, fonte Lato); a alternativa é outra identidade (diga qual) ou nenhum (diga por quê).
        Nunca deixe a identidade visual ou o design system como pergunta em aberto: decida aqui, com o motivo, e cite em "requirements" o
        requisito não funcional de qualidade que a decisão atende (responsivo, acessível por teclado, contraste), dizendo em "verification" como ele se prova.
        O tema (cores claras e escuras, cor de marca, neutros, raio e densidade) é decisão da pessoa, que escolhe na tela entre as propostas do Spock:
        não escreva "designSystem.theme" e não deixe o tema como pergunta em aberto.
        O formato da interface (SPA ou site, menu lateral ou barra superior, gaveta, janela ou página para criar e editar) o motor calcula sozinho dos sinais do
        escopo e mostra para a pessoa aprovar: nunca o deixe como pergunta em aberto. Em "interfaceLayout" (opcional) escreva só o que você decide de modo
        diferente da recomendação, sempre com o motivo em "reason"; a lista dos recursos (as entidades que a pessoa lista e edita) fica em "data" e "components".
        Com API existente, o menu e os títulos sairiam com os nomes do contrato (muitas vezes identificadores em inglês, como "tenants"). Para cada recurso
        cujo nome no contrato não é o que a pessoa lê, escreva em "interfaceLayout.resources" o "name" como está no contrato (o primeiro trecho do caminho)
        e em "label" o nome em português que o projeto usa (até 40 caracteres, um por recurso). "label" e "covers" não precisam de "reason". Se a ideia e a
        especificação não disserem como chamar, deixe sem "label" e pergunte à pessoa: não traduza por conta própria.
        O menu segue o contrato: uma tela que a ideia ou a especificação pede e que não é um recurso dele (ou que junta mais de um, como um assistente de
        entrada de cliente) só aparece se você a escrever. Dê uma entrada com o "name" da tela pedida, o "label" e em "covers" os nomes, como no contrato, dos
        recursos que ela reúne: ela entra no menu no lugar deles. Confira que toda tela pedida está no menu, por recurso ou por "covers".
        A estrutura de pastas do código (uma pasta por feature, com a tela, um service por domínio com a chamada da API e shared só para o que duas ou mais features usam)
        também é calculada pelo motor e aprovada junto: o padrão é "feature-folders". Só escreva "structure": "by-type" se o projeto existente já se organiza por tipo de
        arquivo e você decidiu mantê-lo, com o motivo em "reason"; nunca deixe a estrutura de pastas como pergunta em aberto.
        """;

    public const string Backlog = """
        {"epics": [{"id": "EPIC-01", "title": "...", "stories": [{"id": "US-01", "title": "Como <usuário>, quero <ação> para <benefício>",
          "requirements": ["REQ-01"], "acceptance": ["Dado ..., quando ..., então ..."], "estimate": "P|M|G"}]}]}
        """;

    public const string BacklogRules = """
        Ids únicos em todo o backlog. Todo requisito da especificação precisa de ao menos uma história. Cada história tem ao
        menos um critério de aceite e cita só requisitos que existem. Ordene do que destrava mais para o que destrava menos.
        """;

    // Um critério por linha, com as opções que ele favorece: é o que o fator cita em "criterion" e "favors".
    public static string Criteria()
    {
        var text = new StringBuilder();
        foreach (var question in OrganizationReferences.DecisionCriteria.GroupBy(criterion => criterion.Question))
        {
            var first = question.First();
            text.Append("Pergunta ").Append(question.Key).Append(' ').Append(first.QuestionTitle).Append(" (análise de ")
                .Append(first.AnalyzedAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).AppendLine("):");
            foreach (var criterion in question)
                text.Append("- ").Append(criterion.Id).Append(": ")
                    .AppendLine(string.Join("; ", criterion.Options.Select(option => $"favorece \"{option.Name}\" quando {option.Text}")));
        }
        return text.ToString().TrimEnd();
    }
}
