using Isdlc.Domain.Automations;

namespace Isdlc.Application.Automations;

/// <summary>
/// One automation's own part: which records start a run and what a run does. The shared part (attempts, failures, who it
/// runs as, the company's switches) is in AutomationRunner.
/// </summary>
public interface IAutomationHandler
{
    AutomationKind Kind { get; }

    /// <summary>Adds a pending run for each record created since then that has none. Returns how many were added.</summary>
    Task<int> QueueAsync(DateTime since, CancellationToken cancellationToken);

    /// <summary>
    /// Runs it: writes Result, ModelName, Status Done and CompletedAt, saves and tells the people concerned.
    /// ServiceUnavailableException and BusinessRuleException mean "try again later".
    /// </summary>
    Task ExecuteAsync(AutomationRun run, CancellationToken cancellationToken);
}
