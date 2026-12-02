using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Core.Evals;

namespace Mariliz.Application.Validation;

public static class ValidationService
{
    public static async Task<ValidationReport> RunAsync(
        IProcessRunner runner, IRunStore store, IProjectFiles files, string root, string projectId,
        Func<CancellationToken, Task<Replanned>> replan, CancellationToken ct, IModelSettings? models = null, IEvalProgress? progress = null,
        IContextProbe? contextProbe = null)
    {
        var fresh = await replan(ct);
        var (declared, declaredError) = DeclaredConfig.TryRead(files);

        var previous = store.ListJournals(projectId)
            .Where(j => j.Evals.Count > 0 && j.Kind is RunKinds.Apply or RunKinds.Validate)
            .OrderByDescending(j => j.StartedAt)
            .FirstOrDefault()?.Evals ?? [];

        var context = new ValidationContext(files, root, fresh.Discovery, ManagedLockFile.Read(files), declared, declaredError, runner,
            async c => (await replan(c)).Plan, previous, models, contextProbe, projectId);

        return await EvalRunner.RunAsync(context, ct, progress);
    }
}
