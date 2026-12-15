namespace Mariliz.Application.Quality.Assessment.Data;

public enum DeleteOutcome
{
    Deleted,
    // A linha não existe mais: alguém a apagou (a própria aplicação, por exemplo). Nada foi tocado.
    Missing
}
