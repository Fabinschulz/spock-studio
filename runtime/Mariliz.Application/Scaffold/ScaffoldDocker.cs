namespace Mariliz.Application.Scaffold;

// O que o esqueleto traz para rodar em contêiner: toda parte criada nasce com o seu Dockerfile e o compose da raiz sobe as
// duas juntas. O conteúdo sai pronto do motor (como o .nvmrc): o agente só grava, e a conferência olha o que importa
// (a imagem-base na linha do plano e os serviços do compose), sem prender o arquivo depois que o projeto evoluir.
internal static class ScaffoldDocker
{
    public const string Part = "contêineres";
    public const string ComposeFile = "docker-compose.yml";
    public const string FrontendUpstream = "backend:8080";

    // "26.13.1" -> "26": a imagem do Node é escolhida pela linha, e o .nvmrc já fixa a versão exata.
    public static string NodeMajor(string version) => version.Split('.')[0];

    public static string BackendImage(string cycle, string flavor) => $"mcr.microsoft.com/dotnet/{flavor}:{cycle}";

    public static string BackendDockerfile(string api, string cycle) => $"""
        # syntax=docker/dockerfile:1
        FROM {BackendImage(cycle, "sdk")} AS build
        WORKDIR /src
        COPY global.json ./
        COPY src/{api}/{api}.csproj src/{api}/
        RUN dotnet restore src/{api}/{api}.csproj
        COPY src/{api}/ src/{api}/
        RUN dotnet publish src/{api}/{api}.csproj -c Release -o /out --no-restore

        FROM {BackendImage(cycle, "aspnet")} AS runtime
        WORKDIR /app
        ENV ASPNETCORE_HTTP_PORTS=8080
        COPY --from=build /out .
        USER $APP_UID
        EXPOSE 8080
        ENTRYPOINT ["dotnet", "{api}.dll"]

        """;

    public const string BackendIgnore = """
        **/bin
        **/obj
        **/.vs
        tests
        Dockerfile
        .dockerignore

        """;

    // Com o backend criado, o upstream tem valor padrão (o serviço do compose). Com um sistema que já existe o Spock não inventa
    // endereço: API_UPSTREAM vem do ambiente de quem sobe o contêiner.
    public static string FrontendDockerfile(string nodeMajor, FrontendApi api) => $"""
        # syntax=docker/dockerfile:1
        FROM node:{nodeMajor}-alpine AS build
        WORKDIR /app
        COPY package.json package-lock.json ./
        # Um lock gerado em outro sistema pode faltar dependências opcionais de plataforma (@emnapi do Vite 8): o npm ci recusa, e o npm install fecha o que falta.
        RUN npm ci || npm install --no-audit --no-fund
        COPY . .
        RUN npm run build

        FROM nginx:stable-alpine AS runtime
        {(api == FrontendApi.Created ? $"ENV API_UPSTREAM={FrontendUpstream}\n" : "")}COPY nginx.conf.template /etc/nginx/templates/default.conf.template
        COPY --from=build /app/dist /usr/share/nginx/html
        EXPOSE 80
        HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 CMD wget -q --spider http://127.0.0.1/ || exit 1

        """;

    // O nginx troca ${API_UPSTREAM} pela variável de ambiente ao subir e deixa $uri e os demais como estão. Sem backend não há
    // /api: um upstream que não existe faria o nginx recusar a subida.
    public static string FrontendNginx(bool withApi) => NginxHead + (withApi ? NginxApi : "") + NginxTail;

    private const string NginxHead = """
        server {
            listen 80;
            server_name _;
            root /usr/share/nginx/html;
            index index.html;


        """;

    private const string NginxApi = """
            location /api/ {
                proxy_pass http://${API_UPSTREAM};
                proxy_set_header Host $host;
                proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
                proxy_set_header X-Forwarded-Proto $scheme;
            }


        """;

    private const string NginxTail = """
            location /assets/ {
                expires 1y;
                add_header Cache-Control "public, immutable";
                try_files $uri =404;
            }

            location / {
                add_header Cache-Control "no-cache";
                try_files $uri $uri/ /index.html;
            }
        }

        """;

    private const string FrontendIgnoreBase = """
        node_modules
        dist
        visual-report
        .git
        *.log
        Dockerfile
        .dockerignore

        """;

    // Na raiz do repositório o contexto do build é a raiz inteira: o que é do Spock e do compose não entra na imagem.
    public static string FrontendIgnore(string directory) =>
        directory == ScaffoldPlans.RootDirectory ? FrontendIgnoreBase + ".spock\nspock-versions.json\ndocker-compose.yml\n" : FrontendIgnoreBase;

    public static string Compose(bool backend, bool frontend, FrontendApi api, string frontendDirectory)
    {
        var text = new System.Text.StringBuilder("services:\n");
        if (backend)
            text.Append("""
                  backend:
                    build: ./backend
                    environment:
                      ASPNETCORE_ENVIRONMENT: Production
                    expose:
                      - "8080"

                """);
        if (frontend)
        {
            text.Append($"""
                  frontend:
                    build: {(frontendDirectory == ScaffoldPlans.RootDirectory ? "." : "./" + frontendDirectory)}
                    ports:
                      - "8080:80"

                """);
            if (backend)
                text.Append($"""
                        environment:
                          API_UPSTREAM: {FrontendUpstream}
                        depends_on:
                          - backend

                    """);
            else if (api == FrontendApi.Existing)
                text.Append("""
                        environment:
                          # host:porta do sistema que já existe. Sem ele o nginx não sobe: API_UPSTREAM=api.exemplo:8080 docker compose up
                          API_UPSTREAM: ${API_UPSTREAM:-}

                    """);
        }
        return text.ToString().TrimEnd('\n') + "\n";
    }
}
