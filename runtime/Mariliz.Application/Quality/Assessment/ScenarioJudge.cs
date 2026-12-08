namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// O juiz de cenário. Uma regra do motor, sem modelo e sem opinião do executor: olha o que cada passo devolveu e o que está no
/// disco. "A página abriu" não aprova nada, porque todo cenário aceito afirma ao menos uma expectativa.
/// </summary>
public static class ScenarioJudge
{
    /// <param name="Steps">Um resultado por passo do plano, na ordem; o que não rodou vem como <see cref="StepStates.Skipped"/>.</param>
    /// <param name="Interruption">Por que a execução parou no meio (cancelamento, prazo, navegador): só muda o resultado quando nenhum passo falhou antes.</param>
    public static ScenarioResult Judge(
        PlanScenario scenario,
        IReadOnlyList<StepResult> steps,
        IReadOnlyList<EvidenceRef> evidence,
        IReadOnlyList<string> notes,
        string? interruption,
        Func<EvidenceRef, bool> evidenceIntact)
    {
        ScenarioResult Result(string state, string? code) => new(scenario.Id, scenario.Title, state, code, code is null ? null : Reason(code), steps, evidence, notes);

        // O primeiro passo que não deu certo decide: o que veio depois não foi executado.
        if (steps.FirstOrDefault(step => step.State is StepStates.Unmet or StepStates.Blocked) is { } problem)
        {
            var code = problem.Code ?? (problem.State == StepStates.Unmet ? ExecutionCodes.ExpectationNotMet : ExecutionCodes.StepError);
            return Result(problem.State == StepStates.Unmet ? ScenarioStates.Failed : ScenarioStates.Blocked, code);
        }

        if (steps.Count != scenario.Steps.Count || steps.Any(step => step.State != StepStates.Done))
            return Result(ScenarioStates.Inconclusive, interruption ?? ExecutionCodes.StepsIncomplete);

        // Uma expectativa atendida só vale com a evidência dela no disco e com o hash que foi registrado.
        for (var index = 0; index < scenario.Steps.Count; index++)
        {
            if (!StepKinds.IsExpectation(scenario.Steps[index].Kind)) continue;
            if (!evidence.Any(item => item.StepIndex == index && evidenceIntact(item)))
                return Result(ScenarioStates.Inconclusive, ExecutionCodes.EvidenceMissing);
        }
        return Result(ScenarioStates.Passed, null);
    }

    public static string Reason(string code) => code switch
    {
        ExecutionCodes.LocatorAmbiguous => "O localizador encontrou mais de um elemento. O Spock não escolhe um deles: o cenário ficou bloqueado.",
        ExecutionCodes.LocatorNotFound => "O elemento não apareceu na tela dentro do prazo.",
        ExecutionCodes.ExpectationNotMet => "Uma expectativa do cenário não se cumpriu dentro do prazo.",
        ExecutionCodes.UndeclaredWrite => "A aplicação tentou uma alteração que o cenário não declarou. A requisição foi barrada antes de sair.",
        ExecutionCodes.CredentialsMissing => "A credencial de teste não está na memória do Spock. Informe-a de novo.",
        ExecutionCodes.WriteNotConfirmed => "O cenário altera dados num ambiente que não é o local e não foi confirmado.",
        ExecutionCodes.StepError => "O passo não pôde ser executado.",
        ExecutionCodes.BrowserFailed => "O navegador parou de responder no meio do cenário.",
        ExecutionCodes.ScenarioTimeout => "O cenário passou do tempo máximo e foi interrompido.",
        ExecutionCodes.RunCancelled => "A execução foi cancelada no meio do cenário.",
        ExecutionCodes.TotalTimeout => "A execução passou do tempo máximo antes deste cenário.",
        ExecutionCodes.StepsIncomplete => "Nem todos os passos foram executados.",
        ExecutionCodes.EvidenceMissing => "A expectativa foi atendida, mas a evidência dela não está no disco com o hash registrado.",
        ExecutionCodes.EngineRestarted => "O Spock foi encerrado no meio da execução.",
        ExecutionCodes.ApiUnreachable => "Não foi possível conectar à API da aplicação.",
        ExecutionCodes.ApiTimeout => "A API não respondeu dentro do prazo do passo.",
        ExecutionCodes.ApiTls => "A conexão segura com a API falhou: o certificado não foi aceito.",
        ExecutionCodes.ApiUnavailable => "Este Spock não tem o cliente de API: o cenário não pôde ser executado.",
        ExecutionCodes.A11yViolation => "A página tem violações das regras de acessibilidade que o cenário conferiu.",
        var data when data.StartsWith("DATA_", StringComparison.Ordinal) => "Os dados de teste do plano de dados não puderam ser criados no banco de teste. Nenhum cenário rodou. O relatório diz o que foi criado e o que foi limpo.",
        var other when other.StartsWith("NETWORK_", StringComparison.Ordinal) => "A aplicação pediu uma origem que a avaliação não permite. A requisição foi barrada.",
        _ => "O passo não pôde ser executado."
    };
}
