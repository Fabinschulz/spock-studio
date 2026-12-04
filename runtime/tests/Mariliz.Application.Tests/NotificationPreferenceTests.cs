using System.Net;
using System.Net.Http;
using System.Text;
using Mariliz.Application.Protocol;
using Mariliz.Application.Settings;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Settings;

namespace Mariliz.Application.Tests;

public sealed class NotificationPreferenceTests : IDisposable
{
    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public void Salva_e_le_preferencias()
    {
        var store = new FileNotificationPreferenceStore(_project.DataDir);
        Assert.True(store.Get().Approval);

        var saved = store.Save(new NotificationPreferences(Approval: false, RoutineFailed: true, SyncFinished: true));
        Assert.False(saved.Approval);
        Assert.True(store.Get().SyncFinished);
    }

    [Fact]
    public void Protocolo_anuncia_e_atualiza()
    {
        var store = new FileNotificationPreferenceStore(_project.DataDir);
        var locales = new FileLocalePreferenceStore(_project.DataDir);
        var updatePrefs = new FileUpdatePreferenceStore(_project.DataDir);
        var session = new EngineSession("test", notifications: store, locales: locales, updatePrefs: updatePrefs,
            updates: new UpdateChecker(new NotFoundHandler()));
        var hello = session.Handle("""{"v":1,"kind":"request","id":"0","method":"engine.hello","params":{"protocol":[1],"hostVersion":"t"}}""").Response;
        Assert.Contains("settings.notifications.get", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("settings.locale.get", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("settings.updates.get", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));

        var updated = session.Handle("""{"v":1,"kind":"request","id":"1","method":"settings.notifications.set","params":{"approval":false,"syncFinished":true}}""").Response;
        Assert.Null(updated["error"]);
        Assert.False(updated["result"]!["approval"]!.GetValue<bool>());
        Assert.True(updated["result"]!["syncFinished"]!.GetValue<bool>());
        Assert.True(updated["result"]!["routineFailed"]!.GetValue<bool>());

        var locale = session.Handle("""{"v":1,"kind":"request","id":"2","method":"settings.locale.set","params":{"uiLocale":"en","agentsLocale":"pt-BR"}}""").Response;
        Assert.Null(locale["error"]);
        Assert.Equal("en", locale["result"]!["uiLocale"]!.GetValue<string>());
        Assert.Equal("pt-BR", locale["result"]!["agentsLocale"]!.GetValue<string>());

        var prefs = session.Handle("""{"v":1,"kind":"request","id":"3","method":"settings.updates.set","params":{"autoCheck":false,"intervalHours":12}}""").Response;
        Assert.Null(prefs["error"]);
        Assert.False(prefs["result"]!["autoCheck"]!.GetValue<bool>());
        Assert.Equal(12, prefs["result"]!["intervalHours"]!.GetValue<int>());

        var updates = session.Handle("""{"v":1,"kind":"request","id":"4","method":"settings.updates.check","params":{}}""").Response;
        Assert.Null(updates["error"]);
        Assert.Equal("test", updates["result"]!["currentVersion"]!.GetValue<string>());
        Assert.False(updates["result"]!["newerAvailable"]!.GetValue<bool>());
    }

    private sealed class NotFoundHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            });
    }
}
