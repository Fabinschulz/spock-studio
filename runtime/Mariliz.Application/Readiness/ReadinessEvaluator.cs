using Mariliz.Application.Execution;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Readiness;

internal sealed record Evaluation(
    string State, ReadinessImpact Impact, IReadOnlyList<ReadinessQuestion> Questions, IReadOnlyList<string> Opened, IReadOnlyList<string> Closed);

/// <summary>
/// A decisão de prontidão, pura: ticket, sinais e mapa entram, estado e perguntas saem. Nenhuma leitura de disco, rede ou relógio, e nenhum modelo:
/// o mesmo ticket com as mesmas respostas dá o mesmo resultado. Pergunta bloqueante aberta é a única coisa que impede <see cref="ReadinessStates.Implementable"/>.
/// </summary>
internal static class ReadinessEvaluator
{
    public const int MaxFollowUps = 2;

    public static Evaluation Evaluate(RuleContext context, IReadOnlyList<ReadinessQuestion> previous, int round)
    {
        var (hasImpact, notes) = ReadinessRules.Gate(context.Signals, context.Map);
        var allNotes = new List<string>(notes);
        if (!context.Map.Checked) allNotes.Add("O mapa de dependentes do projeto não respondeu: o impacto no código é Sem dado.");
        var impact = new ReadinessImpact(hasImpact, context.Signals.Kind, context.Signals.Risk, context.Signals.Signals, context.Map.Dependents,
            context.Map.Tests, context.Map.Checked ? context.Map.EvidenceFiles : null, context.Map.Checked ? "rules_and_map" : "rules", allNotes);

        var questions = previous.ToList();
        var opened = new List<string>();
        var closed = new List<string>();

        if (!hasImpact)
        {
            for (var i = 0; i < questions.Count; i++)
            {
                if (questions[i].Status != ReadinessQuestionStatuses.Open) continue;
                questions[i] = questions[i] with { Status = ReadinessQuestionStatuses.Resolved, ClosedInRound = round, ClosedBy = "no_impact" };
                closed.Add(questions[i].Id);
            }
            return new Evaluation(ReadinessStates.NoImpact, impact, questions, opened, closed);
        }

        var hits = new List<RuleHit>();
        foreach (var rule in ReadinessRules.All)
        {
            if (rule.TicketSatisfies(context)) continue;
            hits.AddRange(rule.Trigger(context));
        }

        var present = questions.Select(question => question.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var hit in hits)
        {
            if (present.Contains(hit.Id)) continue;
            var rule = ReadinessRules.Find(hit.Rule)!;
            questions.Add(new ReadinessQuestion(hit.Id, rule.Code, ReadinessOrigins.Rule, rule.Blocking, hit.Text ?? rule.Question, rule.Why, rule.Owners, hit.Evidence,
                ReadinessQuestionStatuses.Open, null, round, null, null, []));
            present.Add(hit.Id);
            opened.Add(hit.Id);
        }

        // Uma pergunta aberta de regra que o ticket deixou de provocar (alguém completou o ticket) fecha sozinha, e o registro diz que foi o ticket.
        var firing = hits.Select(hit => hit.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < questions.Count; i++)
        {
            var question = questions[i];
            if (question.Status != ReadinessQuestionStatuses.Open || question.Origin != ReadinessOrigins.Rule) continue;
            if (firing.Contains(RootId(questions, question))) continue;
            questions[i] = question with { Status = ReadinessQuestionStatuses.Resolved, ClosedInRound = round, ClosedBy = "ticket" };
            closed.Add(question.Id);
        }

        var blocking = questions.Count(question => question is { Status: ReadinessQuestionStatuses.Open, Blocking: true });
        return new Evaluation(blocking > 0 ? ReadinessStates.Blocked : ReadinessStates.Implementable, impact, questions, opened, closed);
    }

    /// <summary>Registra a resposta e fecha, mantém aberta ou abre um seguimento, conforme o que ela trouxe. Resposta inválida fica registrada e não conta.</summary>
    public static (IReadOnlyList<ReadinessQuestion> Questions, IReadOnlyList<string> Opened, IReadOnlyList<string> Closed) Answer(
        IReadOnlyList<ReadinessQuestion> current, string questionId, ReadinessAnswerInput input, RuleContext context, DateTimeOffset now, string actor, int round)
    {
        var questions = current.ToList();
        var index = questions.FindIndex(question => question.Id == questionId);
        if (index < 0) throw new EngineException(ReadinessErrors.QuestionNotFound, "Essa pergunta não existe nesta tarefa.");
        var question = questions[index];
        if (question.Status != ReadinessQuestionStatuses.Open)
            throw new EngineException(ReadinessErrors.QuestionClosed, "Essa pergunta já foi respondida ou dispensada. Reavalie a tarefa para ver o estado atual.");

        var opened = new List<string>();
        var closed = new List<string>();
        var check = ReadinessText.CheckAnswer(input.Text, question.Text);
        var text = (input.Text ?? "").Trim();
        if (!check.Valid)
        {
            questions[index] = question with { Answers = [.. question.Answers, Record(now, actor, input, text, false, false, check.Note)] };
            return (questions, opened, closed);
        }

        var rule = ReadinessRules.Find(question.Rule);
        var needs = rule?.Needs ?? Needs.Words(4);
        var chain = ChainAnswers(questions, question).Append(text).ToList();
        var basis = needs.Elements.Count == 0 ? string.Join('\n', chain) : context.Ticket.Corpus + "\n" + string.Join('\n', chain);
        var (satisfied, missing) = needs.Check(basis);

        if (satisfied)
        {
            questions[index] = question with
            {
                Status = ReadinessQuestionStatuses.Answered, ClosedInRound = round, ClosedBy = "person",
                Answers = [.. question.Answers, Record(now, actor, input, text, true, true, null)]
            };
            closed.Add(question.Id);
            return (questions, opened, closed);
        }

        if (needs.Elements.Count == 0 || Depth(questions, question) > MaxFollowUps)
        {
            var note = needs.Elements.Count == 0
                ? $"A resposta ainda está curta: escreva ao menos {needs.MinWords} palavras com o que foi decidido ou a fonte."
                : "Ainda falta: " + string.Join("; ", missing) + ". Enquanto ela não vier, a tarefa continua impedida: complete o ticket ou responda de novo; esta pergunta é obrigatória e não se dispensa.";
            questions[index] = question with { Answers = [.. question.Answers, Record(now, actor, input, text, true, false, note)] };
            return (questions, opened, closed);
        }

        var followUpId = RootId(questions, question) + "-f" + Depth(questions, question);
        questions[index] = question with
        {
            Status = ReadinessQuestionStatuses.Answered, ClosedInRound = round, ClosedBy = "person",
            Answers = [.. question.Answers, Record(now, actor, input, text, true, false, "Faltou: " + string.Join("; ", missing) + ".")]
        };
        closed.Add(question.Id);
        questions.Add(new ReadinessQuestion(followUpId, question.Rule, question.Origin, question.Blocking,
            "Obrigado. Ainda faltou informar: " + string.Join("; ", missing) + ". Pode complementar?", question.Why, question.Owners, null,
            ReadinessQuestionStatuses.Open, question.Id, round, null, null, []));
        opened.Add(followUpId);
        return (questions, opened, closed);
    }

    /// <summary>Dispensa uma pergunta OPCIONAL com um motivo escrito. A obrigatória não se dispensa: só fecha por resposta suficiente ou quando o ticket passa a dizer o que faltava.</summary>
    public static (IReadOnlyList<ReadinessQuestion> Questions, IReadOnlyList<string> Closed) Dismiss(
        IReadOnlyList<ReadinessQuestion> current, string questionId, string reason, string? who, DateTimeOffset now, string actor, int round)
    {
        var questions = current.ToList();
        var index = questions.FindIndex(question => question.Id == questionId);
        if (index < 0) throw new EngineException(ReadinessErrors.QuestionNotFound, "Essa pergunta não existe nesta tarefa.");
        var question = questions[index];
        if (question.Status != ReadinessQuestionStatuses.Open)
            throw new EngineException(ReadinessErrors.QuestionClosed, "Essa pergunta já foi respondida ou dispensada. Reavalie a tarefa para ver o estado atual.");
        if (question.Blocking)
            throw new EngineException(ReadinessErrors.RequiredNotDismissable,
                "Essa pergunta é obrigatória e não pode ser dispensada: responda, ou complete o ticket com o que falta e reavalie a tarefa.");

        var check = ReadinessText.CheckAnswer(reason, "", ReadinessText.MinDismissChars, 4);
        if (!check.Valid) throw new EngineException(ReadinessErrors.ReasonInvalid, "Para dispensar, explique o motivo (ao menos 20 caracteres): " + check.Note);

        var entry = new ReadinessAnswer(now, actor, ReadinessAnswerKinds.Dismiss, ReadinessAnswerSources.Other, Clean(who, ReadinessText.MaxWhoChars), SecretScanner.RedactLines(reason.Trim()), null, true, true, null);
        questions[index] = question with
        {
            Status = ReadinessQuestionStatuses.Dismissed, ClosedInRound = round, ClosedBy = "person", Answers = [.. question.Answers, entry]
        };
        return (questions, [question.Id]);
    }

    public static string RootId(IReadOnlyList<ReadinessQuestion> questions, ReadinessQuestion question)
    {
        var seen = 0;
        while (question.ParentId is { } parent && seen++ < 8)
        {
            var next = questions.FirstOrDefault(item => item.Id == parent);
            if (next is null) break;
            question = next;
        }
        return question.Id;
    }

    // Quantas perguntas já vieram antes desta na mesma cadeia (a raiz é 1).
    private static int Depth(IReadOnlyList<ReadinessQuestion> questions, ReadinessQuestion question)
    {
        var depth = 1;
        while (question.ParentId is { } parent && depth < 8)
        {
            var next = questions.FirstOrDefault(item => item.Id == parent);
            if (next is null) break;
            question = next;
            depth++;
        }
        return depth;
    }

    private static IEnumerable<string> ChainAnswers(IReadOnlyList<ReadinessQuestion> questions, ReadinessQuestion question)
    {
        var chain = new List<ReadinessQuestion> { question };
        var cursor = question;
        while (cursor.ParentId is { } parent && chain.Count < 8 && questions.FirstOrDefault(item => item.Id == parent) is { } next)
        {
            chain.Insert(0, next);
            cursor = next;
        }
        return chain.SelectMany(item => item.Answers).Where(answer => answer is { Valid: true, Kind: ReadinessAnswerKinds.Answer }).Select(answer => answer.Text);
    }

    private static ReadinessAnswer Record(DateTimeOffset now, string actor, ReadinessAnswerInput input, string text, bool valid, bool sufficient, string? note) =>
        new(now, actor, ReadinessAnswerKinds.Answer, input.Source, Clean(input.Who, ReadinessText.MaxWhoChars), SecretScanner.RedactLines(text), Clean(input.Reference, ReadinessText.MaxReferenceChars), valid, sufficient, note);

    private static string? Clean(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : SecretScanner.RedactLines(ReadinessText.Flat(value, max));
}

/// <param name="Source">Um de <see cref="ReadinessAnswerSources.All"/>.</param>
public sealed record ReadinessAnswerInput(string Text, string Source, string? Who, string? Reference);
