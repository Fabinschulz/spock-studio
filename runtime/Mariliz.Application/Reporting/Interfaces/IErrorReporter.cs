namespace Mariliz.Application.Reporting;

// Porta do envio de relatórios de erro (ADR-0012): nada no motor conhece o serviço que recebe. Quem implementa nunca lança e
// nunca atrasa o chamador: enviar é um favor, e o motor funciona igual sem ele.
public interface IErrorReporter
{
    void Report(Exception exception);

    // Esvazia a fila antes de o processo sair, esperando no máximo o prazo.
    void Flush(TimeSpan timeout);
}
