namespace Mariliz.Application.Databases;

/// <summary>Como um arquivo do projeto que liga o banco à IDE está em relação ao que o Spock geraria da declaração.</summary>
public enum IdeLinkState
{
    /// <summary>O arquivo ou o trecho não existe: o plano do Harness ainda não o gravou.</summary>
    Absent,
    InSync,
    /// <summary>Existe e é diferente do que o Spock geraria (edição à mão ou declaração que mudou depois do plano).</summary>
    Differs,
    /// <summary>Não deu para ler: o formato não se edita com segurança ou o arquivo está bloqueado.</summary>
    Unreadable
}
