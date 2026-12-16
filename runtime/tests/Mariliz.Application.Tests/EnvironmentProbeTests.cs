using System.Net;
using System.Net.Sockets;
using System.Text;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A sonda e a resolução de nomes de verdade, contra um servidor HTTP mínimo neste computador. Nada sai para a rede.
public sealed class EnvironmentProbeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // O nome da URL não existe: se a sonda resolvesse o nome em vez de usar o endereço conferido, a conexão falharia.
    [Fact]
    public async Task A_sonda_conecta_no_endereco_conferido_e_nao_resolve_o_nome_de_novo()
    {
        using var server = new TinyHttpServer(_ => "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok");

        var reply = await new HttpEnvironmentProbe().GetAsync(new Uri($"http://app.nao-existe.invalid:{server.Port}/painel"), IPAddress.Loopback, None);

        Assert.Equal((200, null, false), (reply.Status, reply.Location, reply.AuthChallenge));
        var request = Assert.Single(server.Requests);
        Assert.StartsWith("GET /painel HTTP/1.1", request, StringComparison.Ordinal);
        Assert.Contains($"Host: app.nao-existe.invalid:{server.Port}", request, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_sonda_nao_segue_redirecionamento_nem_manda_cookie_ou_credencial()
    {
        using var server = new TinyHttpServer(_ => "HTTP/1.1 302 Found\r\nLocation: http://169.254.169.254/latest/meta-data/\r\nSet-Cookie: sessao=abc\r\nContent-Length: 0\r\n\r\n");
        var probe = new HttpEnvironmentProbe();
        var url = new Uri($"http://localhost:{server.Port}/");

        var first = await probe.GetAsync(url, IPAddress.Loopback, None);
        await probe.GetAsync(url, IPAddress.Loopback, None);

        Assert.Equal((302, "http://169.254.169.254/latest/meta-data/"), (first.Status, first.Location));
        Assert.Equal(2, server.Requests.Count);
        Assert.All(server.Requests, request =>
        {
            Assert.DoesNotContain("cookie:", request, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("authorization:", request, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task A_sonda_reconhece_o_pedido_de_autenticacao()
    {
        using var server = new TinyHttpServer(_ => "HTTP/1.1 401 Unauthorized\r\nWWW-Authenticate: Basic realm=\"x\"\r\nContent-Length: 0\r\n\r\n");

        var reply = await new HttpEnvironmentProbe().GetAsync(new Uri($"http://localhost:{server.Port}/"), IPAddress.Loopback, None);

        Assert.Equal((401, true), (reply.Status, reply.AuthChallenge));
    }

    [Fact]
    public async Task Porta_fechada_vira_falha_de_conexao_sem_detalhe()
    {
        // A porta fica presa sem ouvir: recusa a conexão e nenhum outro teste em paralelo consegue ocupá-la, o que acontecia
        // quando ela era liberada antes do pedido e a conexão caía no servidor de outro teste.
        using var reserved = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        reserved.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)reserved.LocalEndPoint!).Port;

        var failure = await Assert.ThrowsAsync<EnvironmentProbeException>(() => new HttpEnvironmentProbe().GetAsync(new Uri($"http://localhost:{port}/"), IPAddress.Loopback, None));

        Assert.Equal(ProbeFailures.Refused, failure.Code);
        Assert.Equal(ProbeFailures.Refused, failure.Message);
    }

    [Fact]
    public async Task A_resolucao_devolve_o_proprio_IP_literal_o_loopback_do_localhost_e_nada_para_nome_inexistente()
    {
        var resolver = new SystemHostResolver();

        Assert.Equal([IPAddress.Parse("10.1.2.3")], await resolver.ResolveAsync("10.1.2.3", None));
        Assert.Equal([IPAddress.IPv6Loopback], await resolver.ResolveAsync("::1", None));
        var localhost = await resolver.ResolveAsync("localhost", None);
        Assert.NotEmpty(localhost);
        Assert.All(localhost, address => Assert.True(IPAddress.IsLoopback(address)));
        Assert.Empty(await resolver.ResolveAsync("nao-existe.invalid", None));
    }

    // O caminho inteiro com rede de verdade: a aplicação local tenta mandar a conferência para o serviço de metadados.
    [Fact]
    public async Task Uma_aplicacao_local_que_redireciona_para_metadados_e_barrada_sem_nenhuma_conexao_para_fora()
    {
        using var server = new TinyHttpServer(_ => "HTTP/1.1 302 Found\r\nLocation: http://169.254.169.254/latest/meta-data/iam/\r\nContent-Length: 0\r\n\r\n");
        var resolver = new SystemHostResolver();
        var environment = await new EnvironmentPolicy(resolver).BuildAsync(
            new EnvironmentInput(EnvironmentKinds.Local, $"http://127.0.0.1:{server.Port}", [], [], false), None);

        var check = await new EnvironmentChecker(new NetworkScopeGuard(resolver), new HttpEnvironmentProbe(), new FakeClock()).CheckAsync(environment, None);

        Assert.Equal((true, 302, NetworkDenials.Origin), (check.Reachable, check.Status, check.ProblemCode));
        Assert.Equal("http://169.254.169.254/latest/meta-data/iam/", Assert.Single(check.Redirects).To);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Uma_aplicacao_local_que_responde_e_conferida_de_ponta_a_ponta()
    {
        using var server = new TinyHttpServer(request => request.StartsWith("GET / ", StringComparison.Ordinal)
            ? "HTTP/1.1 302 Found\r\nLocation: /login?next=%2F\r\nContent-Length: 0\r\n\r\n"
            : "HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n");
        var resolver = new SystemHostResolver();
        var environment = await new EnvironmentPolicy(resolver).BuildAsync(
            new EnvironmentInput(EnvironmentKinds.Local, $"http://127.0.0.1:{server.Port}", [], [], false), None);

        var check = await new EnvironmentChecker(new NetworkScopeGuard(resolver), new HttpEnvironmentProbe(), new FakeClock()).CheckAsync(environment, None);

        Assert.Equal((true, 200, null, AuthenticationHints.LoginRedirect), (check.Reachable, check.Status, check.ProblemCode, check.AuthenticationHint));
        Assert.Equal($"http://127.0.0.1:{server.Port}/login", check.FinalUrl);
        Assert.Equal(2, server.Requests.Count);
    }

    // Um servidor de uma resposta por conexão, só para os testes: aceita qualquer cabeçalho Host, o que o HttpListener não faz.
    private sealed class TinyHttpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Func<string, string> _respond;

        public TinyHttpServer(Func<string, string> respond)
        {
            _respond = respond;
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        public int Port { get; }

        public List<string> Requests { get; } = [];

        private async Task AcceptAsync()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await using var stream = client.GetStream();
                    var request = await ReadHeadAsync(stream);
                    lock (Requests) Requests.Add(request);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(_respond(request).Replace("\r\n\r\n", "\r\nConnection: close\r\n\r\n", StringComparison.Ordinal)), _stop.Token);
                }
            }
            catch (Exception failure) when (failure is OperationCanceledException or SocketException or ObjectDisposedException or IOException)
            {
            }
        }

        private async Task<string> ReadHeadAsync(NetworkStream stream)
        {
            var head = new StringBuilder();
            var buffer = new byte[2048];
            while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                var read = await stream.ReadAsync(buffer, _stop.Token);
                if (read == 0) break;
                head.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }
            return head.ToString();
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }
    }
}
