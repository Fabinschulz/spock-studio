using System.Net;
using Mariliz.Application.Network;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Tests;

public class AddressGuardTests
{
    [Theory]
    [InlineData("127.0.0.1", AddressClass.Loopback)]
    [InlineData("127.8.9.10", AddressClass.Loopback)]
    [InlineData("::1", AddressClass.Loopback)]
    [InlineData("10.0.0.5", AddressClass.Private)]
    [InlineData("172.16.0.1", AddressClass.Private)]
    [InlineData("172.31.255.254", AddressClass.Private)]
    [InlineData("192.168.1.10", AddressClass.Private)]
    [InlineData("100.64.0.1", AddressClass.Private)]
    [InlineData("fc00::1", AddressClass.Private)]
    [InlineData("fd12:3456::1", AddressClass.Private)]
    [InlineData("169.254.10.10", AddressClass.LinkLocal)]
    [InlineData("fe80::1", AddressClass.LinkLocal)]
    [InlineData("169.254.169.254", AddressClass.Metadata)]
    [InlineData("169.254.170.2", AddressClass.Metadata)]
    [InlineData("100.100.100.200", AddressClass.Metadata)]
    [InlineData("fd00:ec2::254", AddressClass.Metadata)]
    [InlineData("fd00:ec2::23", AddressClass.Metadata)]
    [InlineData("169.254.170.23", AddressClass.Metadata)]
    [InlineData("168.63.129.16", AddressClass.Metadata)]
    [InlineData("fec0::1", AddressClass.Private)]
    [InlineData("0.0.0.0", AddressClass.Reserved)]
    [InlineData("::", AddressClass.Reserved)]
    [InlineData("224.0.0.1", AddressClass.Reserved)]
    [InlineData("255.255.255.255", AddressClass.Reserved)]
    [InlineData("ff02::1", AddressClass.Reserved)]
    [InlineData("172.32.0.1", AddressClass.Public)]
    [InlineData("172.15.0.1", AddressClass.Public)]
    [InlineData("100.63.255.255", AddressClass.Public)]
    [InlineData("93.184.216.34", AddressClass.Public)]
    [InlineData("2606:4700::1111", AddressClass.Public)]
    public void Classifica_o_endereco(string address, AddressClass expected) =>
        Assert.Equal(expected, AddressGuard.Classify(IPAddress.Parse(address)));

    // Um IPv4 escondido dentro de um IPv6 vale pelo que ele é: senão ::ffff:127.0.0.1 passaria por endereço público.
    [Theory]
    [InlineData("::ffff:127.0.0.1", AddressClass.Loopback)]
    [InlineData("::ffff:10.1.2.3", AddressClass.Private)]
    [InlineData("::ffff:169.254.169.254", AddressClass.Metadata)]
    [InlineData("64:ff9b::a9fe:a9fe", AddressClass.Metadata)]
    [InlineData("64:ff9b::c0a8:101", AddressClass.Private)]
    [InlineData("::a9fe:a9fe", AddressClass.Metadata)]
    [InlineData("::ffff:0:a9fe:a9fe", AddressClass.Metadata)]
    [InlineData("2002:a9fe:a9fe::1", AddressClass.Metadata)]
    [InlineData("2002:c0a8:101::1", AddressClass.Private)]
    [InlineData("2002:5db8:d822::1", AddressClass.Public)]
    public void Um_IPv4_embutido_num_IPv6_vale_pela_classe_dele(string address, AddressClass expected) =>
        Assert.Equal(expected, AddressGuard.Classify(IPAddress.Parse(address)));

    // Um loopback embutido não é este computador: o pacote sai pela rota de tradução. Não passa como local nem como público.
    [Theory]
    [InlineData("64:ff9b::7f00:1")]
    [InlineData("::7f00:1")]
    [InlineData("2002:7f00:1::1")]
    // Teredo esconde o IPv4 embaralhado (aqui, 169.254.169.254) e a tradução de uso local muda de formato por rede.
    [InlineData("2001:0:4136:e378:8000:63bf:5601:5601")]
    [InlineData("64:ff9b:1:a9fe:a9:fe00::")]
    public void Tunel_ou_traducao_que_nao_se_pode_conferir_nunca_passa(string address) =>
        Assert.Equal(AddressClass.Reserved, AddressGuard.Classify(IPAddress.Parse(address)));

    // A zona (%1) faz parte da comparação de IPAddress: sem tirá-la, o mesmo endereço escaparia da lista.
    [Theory]
    [InlineData("fd00:ec2::254%1", AddressClass.Metadata)]
    [InlineData("fe80::1%3", AddressClass.LinkLocal)]
    public void A_zona_do_IPv6_nao_muda_a_classe(string address, AddressClass expected) =>
        Assert.Equal(expected, AddressGuard.Classify(IPAddress.Parse(address)));

    [Fact]
    public void A_forma_guardada_do_endereco_nao_tem_zona_e_o_mapeado_vira_IPv4()
    {
        Assert.Equal("fd12::1", AddressGuard.Canonical(IPAddress.Parse("fd12::1%4")));
        Assert.Equal("10.0.0.5", AddressGuard.Canonical(IPAddress.Parse("::ffff:10.0.0.5")));
    }

    // A URL normaliza as formas exóticas de escrever um IP; a regra olha o endereço, não o texto.
    [Theory]
    [InlineData("http://2130706433/")]
    [InlineData("http://0x7f.0.0.1/")]
    [InlineData("http://0177.0.0.1/")]
    [InlineData("http://127.1/")]
    public void As_formas_exoticas_de_escrever_o_loopback_caem_na_mesma_classe(string url)
    {
        var host = NetworkOrigins.HostOf(new Uri(url));

        Assert.True(IPAddress.TryParse(host, out var address), host);
        Assert.Equal(AddressClass.Loopback, AddressGuard.Classify(address!));
    }

    [Theory]
    [InlineData("metadata.google.internal", true)]
    [InlineData("METADATA.google.internal.", true)]
    [InlineData("metadata", true)]
    [InlineData("api.exemplo.test", false)]
    public void Reconhece_os_nomes_dos_servicos_de_metadados(string host, bool expected) =>
        Assert.Equal(expected, AddressGuard.IsMetadataHost(host));
}

public class NetworkScopeGuardTests
{
    private static readonly IPAddress Public = IPAddress.Parse("93.184.216.34");

    // Sem "pinned" é a primeira conferência, a que fixa.
    private static NetworkScope Scope(bool loopback = false, bool privateNetwork = false, string[]? origins = null, string[]? readOnly = null, PinnedHost[]? pinned = null) =>
        new(loopback, privateNetwork, origins ?? ["https://app.exemplo.test:443"], readOnly ?? [], pinned);

    private static NetworkDecision Evaluate(NetworkScope scope, string url, params string[] addresses) =>
        NetworkScopeGuard.Evaluate(scope, new Uri(url), write: false, [.. addresses.Select(IPAddress.Parse)]);

    [Fact]
    public void Origem_da_lista_com_endereco_publico_passa()
    {
        var decision = Evaluate(Scope(), "https://app.exemplo.test/pedidos?pagina=2", "93.184.216.34");

        Assert.True(decision.Allowed);
        Assert.Equal([Public], decision.Addresses);
    }

    [Theory]
    [InlineData("https://outro.exemplo.test/")]
    // Mesma máquina, outro esquema ou outra porta: é outra origem.
    [InlineData("http://app.exemplo.test/")]
    [InlineData("https://app.exemplo.test:8443/")]
    [InlineData("https://app.exemplo.test.evil.test/")]
    public void Origem_fora_da_lista_e_negada_antes_de_resolver_o_nome(string url)
    {
        var denied = NetworkScopeGuard.Static(Scope(), new Uri(url), write: false);

        Assert.Equal(NetworkDenials.Origin, denied?.Code);
    }

    [Theory]
    [InlineData("ftp://app.exemplo.test/")]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,oi")]
    public void So_http_e_https_passam(string url) =>
        Assert.Equal(NetworkDenials.Scheme, NetworkScopeGuard.Static(Scope(), new Uri(url), write: false)?.Code);

    [Fact]
    public void Endereco_com_usuario_e_senha_e_negado() =>
        Assert.Equal(NetworkDenials.UrlCredentials, NetworkScopeGuard.Static(Scope(), new Uri("https://ana:segredo@app.exemplo.test/"), write: false)?.Code);

    [Fact]
    public void Origem_so_de_leitura_recusa_escrita_e_aceita_leitura()
    {
        var scope = Scope(readOnly: ["https://cdn.exemplo.test:443"]);
        var url = new Uri("https://cdn.exemplo.test/app.js");

        Assert.Null(NetworkScopeGuard.Static(scope, url, write: false));
        Assert.Equal(NetworkDenials.OriginReadOnly, NetworkScopeGuard.Static(scope, url, write: true)?.Code);
    }

    // Mesmo com a origem na lista e a rede interna autorizada: o serviço de metadados entrega as credenciais da máquina.
    [Theory]
    [InlineData("169.254.169.254")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("fd00:ec2::254")]
    public void Metadados_de_nuvem_nunca_passam(string address)
    {
        var decision = Evaluate(Scope(loopback: true, privateNetwork: true), "https://app.exemplo.test/", address);

        Assert.Equal(NetworkDenials.Metadata, decision.Code);
    }

    [Fact]
    public void O_nome_do_servico_de_metadados_e_negado_mesmo_estando_na_lista()
    {
        var scope = Scope(privateNetwork: true, origins: ["http://metadata.google.internal:80"]);

        Assert.Equal(NetworkDenials.Metadata, NetworkScopeGuard.Static(scope, new Uri("http://metadata.google.internal/computeMetadata/v1/"), write: false)?.Code);
    }

    [Theory]
    [InlineData("169.254.10.10")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    public void Enderecos_reservados_nunca_passam(string address) =>
        Assert.Equal(NetworkDenials.Address, Evaluate(Scope(loopback: true, privateNetwork: true), "https://app.exemplo.test/", address).Code);

    [Fact]
    public void O_proprio_computador_so_passa_no_ambiente_local()
    {
        Assert.Equal(NetworkDenials.Loopback, Evaluate(Scope(), "https://app.exemplo.test/", "127.0.0.1").Code);
        Assert.True(Evaluate(Scope(loopback: true), "https://app.exemplo.test/", "127.0.0.1", "::1").Allowed);
    }

    [Fact]
    public void A_rede_interna_so_passa_quando_autorizada()
    {
        Assert.Equal(NetworkDenials.Private, Evaluate(Scope(), "https://app.exemplo.test/", "10.0.0.5").Code);
        Assert.True(Evaluate(Scope(privateNetwork: true), "https://app.exemplo.test/", "10.0.0.5").Allowed);
    }

    // Uma resposta de DNS que mistura um endereço bom com um ruim deixaria a conexão escolher o ruim.
    [Fact]
    public void Basta_um_endereco_ruim_na_resposta_para_negar() =>
        Assert.Equal(NetworkDenials.Private, Evaluate(Scope(), "https://app.exemplo.test/", "93.184.216.34", "192.168.0.7").Code);

    [Fact]
    public void Nome_que_nao_resolve_e_negado() =>
        Assert.Equal(NetworkDenials.Unresolved, Evaluate(Scope(), "https://app.exemplo.test/").Code);

    // Religação de DNS: o nome foi conferido num endereço interno e depois passa a apontar para outro.
    [Fact]
    public void Depois_de_conferido_o_nome_nao_pode_ir_para_outro_endereco_interno()
    {
        var scope = Scope(privateNetwork: true, pinned: [new PinnedHost("app.exemplo.test", ["10.0.0.5"], false)]);

        Assert.True(Evaluate(scope, "https://app.exemplo.test/", "10.0.0.5").Allowed);
        Assert.True(Evaluate(scope, "https://app.exemplo.test/", "::ffff:10.0.0.5").Allowed);
        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "10.0.0.99").Code);
        // Nem para fora: um nome conferido como interno que vira público levaria a conferência para um servidor de terceiros.
        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "93.184.216.34").Code);
    }

    [Fact]
    public void Um_nome_local_nao_pode_passar_a_apontar_para_fora_do_computador()
    {
        var scope = Scope(loopback: true, pinned: [new PinnedHost("app.exemplo.test", ["127.0.0.1"], false)]);

        Assert.True(Evaluate(scope, "https://app.exemplo.test/", "127.0.0.1").Allowed);
        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "93.184.216.34").Code);
    }

    // Um escopo já fixado em que o nome não aparece: na dúvida, nega.
    [Fact]
    public void Nome_que_nao_foi_conferido_e_negado_num_escopo_fixado()
    {
        var scope = Scope(privateNetwork: true, pinned: []);

        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "93.184.216.34").Code);
        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "10.0.0.5").Code);
    }

    [Fact]
    public void Um_nome_conferido_como_publico_nao_pode_passar_a_apontar_para_dentro()
    {
        var scope = Scope(loopback: true, privateNetwork: true, pinned: [new PinnedHost("app.exemplo.test", [], true)]);

        Assert.True(Evaluate(scope, "https://app.exemplo.test/", "93.184.216.34").Allowed);
        // Um endereço público pode mudar (CDN, balanceador); para dentro, nunca.
        Assert.True(Evaluate(scope, "https://app.exemplo.test/", "93.184.216.99").Allowed);
        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "192.168.0.7").Code);
        Assert.Equal(NetworkDenials.AddressChanged, Evaluate(scope, "https://app.exemplo.test/", "127.0.0.1").Code);
    }

    [Fact]
    public void O_ambiente_local_exige_que_o_endereco_base_seja_deste_computador()
    {
        var url = new Uri("http://app.exemplo.test:3000/");

        Assert.Null(NetworkScopeGuard.RequireLoopback(url, [IPAddress.Loopback, IPAddress.IPv6Loopback]));
        Assert.Equal(NetworkDenials.NotLocal, NetworkScopeGuard.RequireLoopback(url, [IPAddress.Loopback, Public])?.Code);
    }

    [Fact]
    public void A_origem_e_sempre_esquema_nome_e_porta_e_o_que_se_mostra_nao_leva_consulta()
    {
        Assert.Equal("https://app.exemplo.test:443", NetworkOrigins.Of(new Uri("HTTPS://App.Exemplo.TEST./x")));
        Assert.Equal("http://[::1]:3000", NetworkOrigins.Of(new Uri("http://[::1]:3000/")));
        Assert.Equal("::1", NetworkOrigins.HostOf(new Uri("http://[::1]:3000/")));
        Assert.Equal("https://app.exemplo.test/entrar", NetworkOrigins.Display(new Uri("https://app.exemplo.test/entrar?token=abc#x")));
        Assert.Equal("https://app.exemplo.test/painel", NetworkOrigins.Display(new Uri("https://svc:S3cr3t@app.exemplo.test/painel")));
        Assert.Equal("http://localhost:3000/", NetworkOrigins.Display(new Uri("http://localhost:3000")));
        Assert.Equal("javascript:", NetworkOrigins.Display(new Uri("javascript:alert(document.cookie)")));
    }

    [Fact]
    public void Fixar_guarda_so_os_enderecos_que_nao_sao_publicos()
    {
        var pin = NetworkScopeGuard.Pin(new Uri("https://app.exemplo.test/"), [Public, IPAddress.Parse("10.0.0.5")]);

        Assert.Equal("app.exemplo.test", pin.Host);
        Assert.Equal(["10.0.0.5"], pin.Addresses);
        Assert.True(pin.PublicAllowed);
        Assert.False(NetworkScopeGuard.Pin(new Uri("http://localhost:3000/"), [IPAddress.Loopback]).PublicAllowed);
    }
}

public class ValueRedactorTests
{
    private const string Password = "S3nh@ com/espaço&\"aspas\"";

    [Fact]
    public void Troca_o_valor_puro_e_as_formas_em_que_ele_viaja()
    {
        var redactor = new ValueRedactor([Password]);
        var forms = new[]
        {
            Password,
            Uri.EscapeDataString(Password),
            System.Text.RegularExpressions.Regex.Replace(Uri.EscapeDataString(Password), "%[0-9A-F]{2}", match => match.Value.ToLowerInvariant()),
            WebUtility.UrlEncode(Password),
            System.Text.Json.JsonSerializer.Serialize(Password).Trim('"'),
            WebUtility.HtmlEncode(Password),
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Password))
        };

        foreach (var form in forms)
        {
            var text = redactor.Redact($"antes {form} depois");

            Assert.Equal($"antes {ValueRedactor.Marker} depois", text);
        }
    }

    // Cada codificador escapa um conjunto diferente de caracteres: o do formulário do navegador deixa "*" e troca "!",
    // o encodeURIComponent faz o contrário com o espaço, e o JSON escreve o hexadecimal em maiúsculas ou minúsculas.
    [Theory]
    [InlineData("Teste*2024!", "Teste*2024%21")]
    [InlineData("Teste*2024!", "Teste%2A2024%21")]
    [InlineData("Teste*2024!", "Teste%2a2024!")]
    [InlineData("Senha forte!", "Senha%20forte!")]
    [InlineData("Senha forte!", "Senha+forte%21")]
    [InlineData("caf\u00e9 & ch\u00e1", "caf\\u00e9 \\u0026 ch\\u00E1")]
    [InlineData("caf\u00e9 & ch\u00e1", "caf%C3%A9+%26+ch%c3%a1")]
    [InlineData("a<b>\"c'", "a&lt;b&gt;&quot;c&#39;")]
    [InlineData("a<b>\"c'", "a&#x3C;b&#62;\\\"c&apos;")]
    [InlineData("barra/dupla\\", "barra\\/dupla\\\\")]
    public void Qualquer_mistura_de_codificacoes_do_mesmo_valor_e_trocada(string secret, string travelling)
    {
        var redactor = new ValueRedactor([secret]);

        Assert.Equal($"x={ValueRedactor.Marker};", redactor.Redact($"x={travelling};"));
    }

    [Fact]
    public void O_par_usuario_e_senha_da_autenticacao_basica_e_trocado()
    {
        var redactor = new ValueRedactor(["Zx9-senha", "ana:Zx9-senha"]);
        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("ana:Zx9-senha"));

        Assert.Equal($"Authorization: Basic {ValueRedactor.Marker}", redactor.Redact($"Authorization: Basic {basic}"));
        Assert.Equal($"token={ValueRedactor.Marker}", redactor.Redact($"token={basic.TrimEnd('=').Replace('+', '-').Replace('/', '_')}"));
        Assert.Equal(ValueRedactor.Marker, redactor.Redact("ana:Zx9-senha"));
    }

    [Fact]
    public void Um_texto_grande_e_hostil_nao_trava_a_troca()
    {
        var redactor = new ValueRedactor(["%%%%&&&&\\\\"]);
        var hostile = string.Concat(Enumerable.Repeat("%25%&amp;&#38;\\u0025", 20_000));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        redactor.Redact(hostile);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }

    [Fact]
    public void Texto_sem_o_segredo_fica_como_esta()
    {
        var redactor = new ValueRedactor([Password]);

        Assert.Equal("POST /login 200", redactor.Redact("POST /login 200"));
    }

    // Trocar "ab" em todo lugar destruiria a evidência; quem recebe o segredo recusa os curtos, e aqui eles não viram agulha.
    [Fact]
    public void Valor_curto_demais_nao_vira_agulha()
    {
        var redactor = new ValueRedactor(["abc"]);

        Assert.True(redactor.IsEmpty);
        Assert.Equal("abcabc", redactor.Redact("abcabc"));
    }

    [Fact]
    public void Sem_segredo_nao_ha_o_que_trocar() => Assert.True(new ValueRedactor([]).IsEmpty);
}
