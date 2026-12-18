namespace Mariliz.Application.Cloud;

/// <param name="Executable">O CLI oficial do provedor (aws, az, gcloud). Sem shell: executável e argumentos ficam separados.</param>
/// <param name="Arguments">Fixos, com no máximo um nome (perfil, tenant) que o provedor já validou.</param>
/// <param name="ToolName">Como a pessoa conhece o CLI, para o aviso de "não está instalado".</param>
public sealed record CloudLoginPlan(string Executable, IReadOnlyList<string> Arguments, string ToolName)
{
    /// <summary>O comando como a pessoa o digitaria no terminal, para ver o que o Spock vai rodar por ela.</summary>
    public string Command => string.Join(' ', [Executable, .. Arguments]);
}

// O login que o próprio provedor oferece (aws sso login, az login, gcloud auth ...), rodado pelo CLI oficial e só a pedido de uma
// pessoa. Quem decide o comando é o provedor, porque ele conhece os tipos de perfil; o Spock não escreve nem guarda credencial.
public interface ICloudLoginProvider
{
    /// <summary>Recusa com CLOUD_LOGIN_UNAVAILABLE e o motivo quando a conexão não tem login que o Spock saiba fazer (perfil que não existe, chaves fixas).</summary>
    CloudLoginPlan PlanLogin(CloudSettings settings);
}
