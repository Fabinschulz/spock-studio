using System.Text.Json.Nodes;
using Mariliz.Application.Routines;

namespace Mariliz.Application.Tests;

public sealed class RoutineInputBinderTests
{
    [Fact]
    public void Substitui_referencia_completa_por_no()
    {
        var outputs = new Dictionary<string, JsonNode?>
        {
            ["step-a"] = new JsonObject { ["summary"] = "ok", ["count"] = 3 }
        };
        var bound = RoutineInputBinder.Bind(new JsonObject { ["value"] = "${steps.step-a.summary}" }, outputs);
        Assert.Equal("ok", bound["value"]!.GetValue<string>());
    }

    [Fact]
    public void Interpola_referencia_dentro_de_texto()
    {
        var outputs = new Dictionary<string, JsonNode?>
        {
            ["step-a"] = new JsonObject { ["name"] = "api" }
        };
        var bound = RoutineInputBinder.Bind(new JsonObject { ["note"] = "Projeto ${steps.step-a.name}." }, outputs);
        Assert.Equal("Projeto api.", bound["note"]!.GetValue<string>());
    }

    [Fact]
    public void Referencia_ausente_vira_vazio()
    {
        var bound = RoutineInputBinder.Bind(new JsonObject { ["value"] = "${steps.missing.field}" },
            new Dictionary<string, JsonNode?>());
        Assert.Equal("", bound["value"]!.GetValue<string>());
    }
}
