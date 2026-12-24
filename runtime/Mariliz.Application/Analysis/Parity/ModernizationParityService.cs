using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// Os estados de paridade de um par e a declaração da pessoa sobre eles. Ler não grava nada. Declarar é só da pessoa: grava uma declaração nova,
/// com autor e data, que aponta para a anterior do mesmo assunto, e nunca altera nem apaga uma que já existe. As declarações moram no motor,
/// fora do espaço de comparação: recalcular o casamento ou refazer o espaço não as toca.
/// </summary>
/// <param name="observed">Quem lê os cenários observados do par; sem ele nenhum estado sai validado nem como comportamento diferente.</param>
public sealed class ModernizationParityService(
    ModernizationPairService pairs, IParityDeclarationStore store, ParityStateClient states, IClock clock, ParityObservationReader? observed = null)
{
    public const string NotReady = "PARITY_NOT_READY";
    public const string SubjectMissing = "PARITY_DECLARATION_SUBJECT_MISSING";
    public const string TooMany = "PARITY_DECLARATIONS_LIMIT";
    public const int MaxReason = 2000;
    private const int MaxCapabilityId = 700;

    // Ler a declaração que vale e gravar a que a substitui é uma operação só: duas ao mesmo tempo apontariam para a mesma anterior.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Os estados e o relatório do par, com as declarações guardadas. Só lê.</summary>
    /// <param name="inBinding">O escopo de quem pede (o vínculo de uma IDE): um par com projeto fora dele responde como inexistente.</param>
    public async Task<ParityView> ReadAsync(string pairId, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit, Func<string, bool>? inBinding = null)
    {
        var pair = pairs.Require(pairId, inBinding);
        var declarations = store.List(pair.Id);
        return View(await states.ReadAsync(pair, InForce(declarations), ct, limit, observed?.Facts(pair)), declarations);
    }

    /// <summary>Calcula o casamento do par (abre ou refaz o espaço se preciso) e devolve os estados. Grava só no arquivo do par, e só a pessoa pede.</summary>
    public async Task<ParityView> ComputeAsync(string pairId, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit)
    {
        await pairs.RunMatchAsync(pairId, ct, limit);
        return await ReadAsync(pairId, ct, limit);
    }

    public async Task<ParityDeclared> DeclareAsync(string pairId, ParityDeclarationRequest request, CancellationToken ct)
    {
        var pair = pairs.Require(pairId);
        var (verdict, legacy, modern) = Subject(request);
        var (reason, redacted) = Reason(request.Reason, required: !ParityVerdicts.AboutPair.Contains(verdict));
        await _gate.WaitAsync(ct);
        try
        {
            var existing = store.List(pair.Id);
            var inForce = InForce(existing);
            var previous = inForce.FirstOrDefault(item => item.SameSubject(legacy, modern));
            var replaced = previous is null ? inForce : [.. inForce.Where(item => item.Id != previous.Id)];
            if (replaced.Count >= ParityStateWire.MaxDeclarations)
                throw new EngineException(TooMany, $"Um par guarda até {ParityStateWire.MaxDeclarations} declarações em vigor.");
            var declared = new ParityDeclaration(
                Ids.New(ParityDeclaration.IdPrefix), pair.Id, existing.Count == 0 ? 1 : existing.Max(item => item.Sequence) + 1, verdict, legacy, modern, reason,
                ApprovalOrigins.Person, clock.UtcNow, previous?.Id);
            // A declaração é conferida contra o casamento que vale hoje antes de ser gravada: o assunto tem de existir na revisão lida.
            var report = await states.ReadAsync(pair, [.. replaced, declared], ct, observed: observed?.Facts(pair));
            if (!report.Matching.Valid)
                throw new EngineException(NotReady, "O casamento deste par não vale para a revisão atual dos dois índices. Calcule a paridade do par e declare de novo.");
            if (report.Declarations.First(item => item.Id == declared.Id).Effect == ParityDeclarationEffects.Orphaned)
                throw new EngineException(SubjectMissing, "A capacidade declarada não existe na revisão atual do índice deste par. Nada foi gravado.");
            store.Add(declared);
            return new ParityDeclared(View(report, [.. existing, declared]), declared.Id, redacted);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>As declarações que valem hoje: de cada assunto, a que nenhuma outra substituiu, na ordem em que foram gravadas.</summary>
    internal static IReadOnlyList<ParityDeclaration> InForce(IReadOnlyList<ParityDeclaration> all)
    {
        var replaced = all.Select(item => item.Supersedes).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. all.Where(item => !replaced.Contains(item.Id))];
    }

    private static ParityView View(ParityStateReport report, IReadOnlyList<ParityDeclaration> all)
    {
        var replacedBy = all.Where(item => item.Supersedes is not null).GroupBy(item => item.Supersedes!).ToDictionary(group => group.Key, group => group.First().Id);
        return new ParityView(report,
        [
            .. all.OrderByDescending(item => item.Sequence).Select(item => new ParityDeclarationView(
                item.Id, item.Sequence, item.Verdict, item.LegacyCapabilityId, item.ModernCapabilityId, item.Reason, item.Author, item.DeclaredAt, item.Supersedes,
                replacedBy.GetValueOrDefault(item.Id)))
        ]);
    }

    private static (string Verdict, string Legacy, string? Modern) Subject(ParityDeclarationRequest request)
    {
        if (!ParityVerdicts.All.Contains(request.Verdict))
            throw new ParamException($"'verdict' precisa ser um de: {string.Join(", ", ParityVerdicts.All)}.");
        var legacy = CapabilityId(request.LegacyCapabilityId, "legacyCapabilityId");
        if (!ParityVerdicts.AboutPair.Contains(request.Verdict))
        {
            return string.IsNullOrWhiteSpace(request.ModernCapabilityId)
                ? (request.Verdict, legacy, null)
                : throw new ParamException("'modernCapabilityId' não cabe nesta declaração: ela é sobre a capacidade do legado, não sobre um par.");
        }
        if (string.IsNullOrWhiteSpace(request.ModernCapabilityId))
            throw new ParamException("'modernCapabilityId' é obrigatório: confirmar e recusar são sobre um par de capacidades.");
        return (request.Verdict, legacy, CapabilityId(request.ModernCapabilityId, "modernCapabilityId"));
    }

    private static string CapabilityId(string value, string name)
    {
        var id = value.Trim();
        if (id.Length == 0) throw new ParamException($"'{name}' não pode ficar em branco.");
        return id.Length <= MaxCapabilityId && !id.Any(char.IsControl) ? id : throw new ParamException($"'{name}' está fora do formato esperado.");
    }

    private static (string? Reason, bool Redacted) Reason(string? value, bool required)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0)
            return required ? throw new ParamException("'reason' é obrigatório: declarar a capacidade substituída ou não aplicável guarda o porquê.") : (null, false);
        if (text.Length > MaxReason) throw new ParamException($"'reason' passa de {MaxReason} caracteres.");
        var safe = SecretScanner.RedactLines(text);
        return (safe, safe != text);
    }
}
