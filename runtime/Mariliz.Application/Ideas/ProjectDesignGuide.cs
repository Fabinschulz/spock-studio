namespace Mariliz.Application.Ideas;

// O que o agente da sessão precisa para escrever a jornada Da ideia ao projeto sem o Spock chamar modelo: o formato de cada
// etapa (o mesmo do modo Chave), os critérios do §10 do catálogo e onde gravar.
internal static class ProjectDesignGuide
{
    public static string For(string path) => $$"""
        ## Escopo: pergunte antes de escrever

        Antes de escrever qualquer etapa, pergunte à pessoa, de forma objetiva (se ela já deu o escopo no pedido, use-o):
        1. O que o Spock deve criar: só o frontend, só o backend ou frontend e backend? (Se o backend já existe, é só o frontend.)
        2. Já existe um sistema ou API para integrar? Se sim, onde: pasta local, repositório git ou endereço do Swagger/OpenAPI. Com só o frontend, isso é obrigatório.
           Com um sistema existente, pergunte também como ele autentica o cliente (no OpenAPI, os securitySchemes): chave em um cabeçalho
           (diga qual, como X-Api-Key), sessão por cookie com renovação ou sem autenticação. Se a pessoa não souber, deixe "auth" de fora:
           o Spock não cria renovação de sessão que o contrato não pediu.
        3. Onde o código do projeto vive: nesta pasta local, num repositório remoto que já existe (endereço) ou num repositório a criar depois?
           Num repositório remoto, ele é só deste projeto ou tem outros projetos (monorepo)? Com só o frontend, o app de um repositório só
           deste projeto nasce na raiz; num monorepo, em frontend/.
        4. Opcional: algum projeto já autorizado no Spock serve de referência visual?

        Grave a resposta no campo "scope" do arquivo:

        {"create": "frontend|backend|both",
         "existingApi": {"kind": "local|repository|openapi", "location": "pasta, endereço git ou endereço do Swagger", "summary": "opcional: o que o sistema faz",
                         "auth": {"kind": "api-key-header|session-cookie|none", "header": "só com api-key-header: o nome do cabeçalho"} },
         "repository": {"where": "local|existing-remote|new-remote", "url": "só com existing-remote", "layout": "opcional: dedicated|monorepo"},
         "visualReference": "opcional: nome do projeto de referência"}

        {{ScopeText.PromptRules}}
        Nunca escreva usuário, senha ou token em endereços: o Spock recusa o escopo.

        ## O arquivo

        Grave um único arquivo JSON em {{path}} (caminho completo), com cinco campos ("scope" é opcional só quando a pessoa disse que não há o que informar):

        {"idea": "a ideia da pessoa, como ela descreveu ({{IdeaArchitectService.MinIdea}} a {{IdeaArchitectService.MaxIdea}} caracteres)",
         "scope": <escopo>, "specification": <especificação>, "architecture": <arquitetura>, "backlog": <backlog>}

        ## Especificação

        {{IdeaFormats.Specification}}
        {{IdeaFormats.SpecificationRules}}

        ## Arquitetura

        {{IdeaFormats.Architecture}}
        {{IdeaFormats.ArchitectureRules}}

        ## Backlog

        {{IdeaFormats.Backlog}}
        {{IdeaFormats.BacklogRules}}

        ## Critérios do §10 do catálogo (cite pelo id em "criterion" e use o nome da opção em "favors" e "option")

        {{IdeaFormats.Criteria()}}

        ## Regras

        - Escreva em português do Brasil, com frases curtas.
        - Não invente integrações, números, clientes ou fatos da equipe que a pessoa não disse: pergunte a ela ou registre em "openQuestions".
        - Nunca escreva senhas, chaves, tokens ou endereços com credenciais.
        - Não grave os documentos em .spock/arquitetura nem crie código: quem grava é o Spock, depois que a pessoa aprova.

        ## Passos

        1. Grave o arquivo.
        2. Confira com {{Mcp.ProjectDesignTools.CheckTool}} e corrija até passar em todas as verificações.
        3. Peça à pessoa para abrir Da ideia ao projeto no Spock, ler o que você escreveu, aprovar cada etapa e gravar os documentos.
        """;
}
