namespace Mariliz.Application.Cloud;

// Para o provedor que responde oficialmente "quais destas permissões eu tenho" (o Google, com testIamPermissions).
// Sem ele, a verificação faz a leitura mínima de cada capacidade.
public interface ICloudPermissionTester
{
    Task<IReadOnlyDictionary<string, bool>> TestPermissionsAsync(CloudSettings settings, IReadOnlyList<string> permissions, CancellationToken ct);
}
