using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Mariliz.Application.Tests.Support;

// A aplicação de exemplo da avaliação do sistema: um servidor HTTP mínimo no próprio computador, com uma tela de entrada, uma
// lista que chama uma API, uma tela quebrada, uma ambígua, uma que tenta escrever sem declarar e uma que chama outra origem.
// Guarda o que chegou a ela, para o teste provar o que o navegador barrou antes de sair.
internal sealed class SampleApp : IDisposable
{
    private const string Layout = "<!doctype html><html lang='pt-BR'><head><meta charset='utf-8'><title>{0}</title></head><body><nav><a href='/pedidos'>Pedidos</a> <a href='/sobre?origem=menu#topo'>Sobre</a> <a href='/ausente'>Ausente</a> <a href='https://fora.example/x'>Fora</a> <a href='mailto:a@b.test'>Contato</a></nav>{1}</body></html>";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<string> _seen = [];

    public SampleApp(string email, string password)
    {
        Email = email;
        Password = password;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public string Email { get; }

    public string Password { get; }

    public int Port { get; }

    public string BaseUrl => $"http://localhost:{Port}";

    public IReadOnlyList<string> Seen
    {
        get
        {
            lock (_seen) return [.. _seen];
        }
    }

    public void Dispose() => _listener.Stop();

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return;
            }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            var stream = client.GetStream();
            var raw = new List<byte>();
            var buffer = new byte[8192];
            int headEnd;
            while ((headEnd = IndexOfHeadEnd(raw)) < 0)
            {
                var read = await stream.ReadAsync(buffer);
                if (read == 0) return;
                raw.AddRange(buffer.AsSpan(0, read).ToArray());
            }
            var head = Encoding.ASCII.GetString([.. raw.Take(headEnd)]);
            var lines = head.Split("\r\n");
            var first = lines[0].Split(' ');
            var length = lines.Select(line => line.Split(':', 2)).Where(parts => parts.Length == 2 && parts[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                .Select(parts => int.Parse(parts[1].Trim())).FirstOrDefault();
            while (raw.Count < headEnd + 4 + length)
            {
                var read = await stream.ReadAsync(buffer);
                if (read == 0) break;
                raw.AddRange(buffer.AsSpan(0, read).ToArray());
            }
            var body = Encoding.UTF8.GetString([.. raw.Skip(headEnd + 4)]);
            lock (_seen) _seen.Add($"{first[0]} {first[1]}");
            var authorization = lines.Skip(1).Select(line => line.Split(':', 2)).Where(parts => parts.Length == 2 && parts[0].Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                .Select(parts => parts[1].Trim()).FirstOrDefault();
            var (status, headers, content) = Route(first[0], first[1], body, authorization);
            var bytes = Encoding.UTF8.GetBytes(content);
            var response = $"HTTP/1.1 {status}\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n{headers}\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response));
            await stream.WriteAsync(bytes);
        }
        catch (Exception)
        {
        }
    }

    private static int IndexOfHeadEnd(List<byte> data)
    {
        for (var i = 0; i + 3 < data.Count; i++)
            if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10) return i;
        return -1;
    }

    private (string Status, string Headers, string Content) Route(string method, string target, string body, string? authorization)
    {
        var path = target.Split('?')[0];
        string Html(string title, string inner) => string.Format(Layout, title, inner);
        const string HtmlType = "Content-Type: text/html; charset=utf-8\r\n";
        const string JsonType = "Content-Type: application/json\r\n";
        switch ((method, path))
        {
            case ("GET", "/"):
                return ("200 OK", HtmlType, Html("Entrar",
                    "<h1>Entrar</h1><form method='post' action='/login'><label>E-mail <input name='email' type='email'></label>" +
                    "<label>Senha <input name='senha' type='password'></label><button type='submit'>Entrar</button></form>"));
            case ("POST", "/login"):
                var fields = body.Split('&').Select(pair => pair.Split('=', 2)).Where(pair => pair.Length == 2)
                    .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')));
                return fields.GetValueOrDefault("email") == Email && fields.GetValueOrDefault("senha") == Password
                    ? ("302 Found", "Location: /painel\r\nContent-Type: text/plain\r\n", "")
                    : ("200 OK", HtmlType, Html("Entrar", "<h1>Entrar</h1><p>Credenciais inválidas</p>"));
            case ("GET", "/painel"):
                return ("200 OK", HtmlType, Html("Painel", "<h1>Painel</h1><p>Bem-vinda de volta</p>"));
            case ("GET", "/pedidos"):
                return ("200 OK", HtmlType, Html("Pedidos",
                    "<h1>Pedidos</h1><ul id='l'></ul><script>fetch('/api/pedidos').then(r=>r.json()).then(d=>{for(const p of d){const li=document.createElement('li');li.textContent=p;document.getElementById('l').appendChild(li);}});</script>"));
            case ("GET", "/api/pedidos"):
                return ("200 OK", "Content-Type: application/json\r\n", "[\"Pedido 1\",\"Pedido 2\"]");
            // Uma página que mostra o usuário de teste: nenhuma tarja sobre um campo cobriria isto, e a imagem não pode sair.
            case ("GET", "/eco"):
                return ("200 OK", HtmlType, Html("Eco", $"<h1>Eco</h1><p>Olá, {Email}</p>"));
            case ("GET", "/sobre"):
                return ("200 OK", HtmlType, Html("Sobre", "<h1>Sobre</h1><p>Uma aplicação de exemplo.</p>"));
            case ("GET", "/quebrada"):
                return ("200 OK", HtmlType, Html("Quebrada", "<h1>Quebrada</h1><p>Algo deu errado</p>"));
            case ("GET", "/ambigua"):
                return ("200 OK", HtmlType, Html("Ambígua", "<h1>Ambígua</h1><button>Salvar</button><button>Salvar</button>"));
            // Duas páginas para a conferência de acessibilidade, com o gabarito escrito no HTML: a boa atende todas as regras, e a ruim
            // tem botão sem nome (dois), imagem sem alternativa, campo sem rótulo, título vazio, salto de nível, diálogo sem nome, sem
            // região principal e sem título da página.
            case ("GET", "/a11y-boa"):
                return ("200 OK", HtmlType, Html("Boa",
                    "<main><h1>Boa</h1><h2>Filtro</h2><label>Busca <input name='q'></label><button>Buscar</button><button aria-label='Fechar'>x</button>" +
                    "<img src='/logo.png' alt='Logotipo'><a href='/sobre'>Sobre nós</a></main>"));
            case ("GET", "/a11y-ruim"):
                return ("200 OK", HtmlType, Html("",
                    "<h1>Ruim</h1><h3>Salto de nível</h3><h2></h2><button></button><button>Salvar</button><button><svg width='8' height='8'></svg></button>" +
                    "<img src='/logo.png'><input type='text'><dialog open></dialog>"));
            case ("GET", "/escreve"):
                return ("200 OK", HtmlType, Html("Escreve", "<h1>Escreve</h1><script>fetch('/api/apagar',{method:'POST'}).catch(()=>{});</script>"));
            case ("GET", "/externo"):
                return ("200 OK", HtmlType, Html("Externo", "<h1>Externo</h1><script>fetch('http://servico-externo.invalid/dados').catch(()=>{});</script>"));
            case ("GET", "/redireciona"):
                return ("302 Found", $"Location: http://127.0.0.1:{Port}/painel\r\nContent-Type: text/plain\r\n", "");
            case ("POST", "/api/apagar"):
                return ("200 OK", "Content-Type: text/plain\r\n", "apagado");
            // A API de exemplo: JSON, autenticação básica, entrada por corpo JSON, redirecionamentos e um servidor que repete a senha.
            case ("GET", "/api/pedido/1"):
                return ("200 OK", JsonType, "{\"id\":1,\"nome\":\"Pedido 1\",\"itens\":[{\"sku\":\"A1\"}],\"cancelado\":false,\"obs\":null}");
            case ("GET", "/api/protegido"):
                return authorization == "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{Password}"))
                    ? ("200 OK", JsonType, "{\"ok\":true}")
                    : ("401 Unauthorized", "WWW-Authenticate: Basic realm=\"x\"\r\nContent-Type: text/plain\r\n", "negado");
            case ("POST", "/api/entrar"):
                using (var document = System.Text.Json.JsonDocument.Parse(body))
                {
                    var root = document.RootElement;
                    return root.TryGetProperty("email", out var email) && email.GetString() == Email
                        && root.TryGetProperty("senha", out var senha) && senha.GetString() == Password
                        ? ("200 OK", JsonType, "{\"token\":\"abc\",\"usuario\":{\"id\":7}}")
                        : ("401 Unauthorized", JsonType, "{\"erro\":\"credenciais invalidas\"}");
                }
            case ("GET", "/api/eco"):
                return ("200 OK", JsonType, System.Text.Json.JsonSerializer.Serialize(new { eco = Password }));
            case ("GET", "/api/vai"):
                return ("302 Found", "Location: /api/pedidos\r\nContent-Type: text/plain\r\n", "");
            case ("GET", "/api/metadados"):
                return ("302 Found", "Location: http://169.254.169.254/latest/meta-data/\r\nContent-Type: text/plain\r\n", "");
            case ("GET", "/api/texto"):
                return ("200 OK", "Content-Type: text/plain\r\n", "nao e json");
            default:
                return ("404 Not Found", "Content-Type: text/plain\r\n", "nada aqui");
        }
    }
}
