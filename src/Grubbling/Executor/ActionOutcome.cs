namespace Grubbling.Executor;

// What the runner did with one action. Each outcome has a matching entry in the action log.
public enum ActionOutcome
{
    Ran,
    DryRun,
    Skipped,
    Overridden,
    Failed
}
