namespace Arcon.Services;

public sealed record CommandResult(int ExitCode, string Output, bool TimedOut);

public interface ICommandRunner
{
    Task<CommandResult> RunAsync(string fileName, IEnumerable<string> arguments,
                                 CancellationToken ct, TimeSpan? timeout = null);
}
