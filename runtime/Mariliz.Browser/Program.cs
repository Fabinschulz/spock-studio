using System.Text;
using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Browser;

// Um pedido por linha em stdin, uma resposta por linha em stdout. Nada mais é escrito em stdout, e o erro vai para stderr só como
// código: a mensagem de uma falha do Playwright traz o registro da chamada, que inclui o valor digitado.
var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
await using var adapter = new PlaywrightAdapter();

while (await input.ReadLineAsync() is { } line)
{
    WireResponse response;
    var id = 0;
    try
    {
        var request = JsonSerializer.Deserialize<WireRequest>(line, IntegrationJson.Options)!;
        id = request.Id;
        response = await adapter.HandleAsync(request);
    }
    catch (Exception failure)
    {
        await Console.Error.WriteLineAsync(failure.GetType().Name);
        response = new WireResponse(id, false, Error: ExecutionCodes.BrowserFailed);
    }
    await output.WriteLineAsync(JsonSerializer.Serialize(response, IntegrationJson.Options));
    if (response.Id != 0 && response.Ok && adapter.Closed) break;
}
