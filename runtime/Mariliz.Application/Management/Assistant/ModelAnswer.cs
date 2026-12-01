namespace Mariliz.Application.Management.Assistant;

// A resposta mais o identificador do modelo que a escreveu. O identificador fica fora de AssistantAnswer porque essa resposta vai inteira para a interface.
internal sealed record ModelAnswer(AssistantAnswer Answer, string Model);
