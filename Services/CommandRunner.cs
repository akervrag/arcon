using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Arcon.Services;

public sealed class CommandRunner : ICommandRunner
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
    private readonly Encoding _consoleEncoding;

    public CommandRunner()
    {
        // консоль Windows отдаёт текст в OEM-кодировке
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            _consoleEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch
        {
            _consoleEncoding = Encoding.UTF8;
        }
    }

    public async Task<CommandResult> RunAsync(string fileName, IEnumerable<string> arguments,
                                              CancellationToken ct, TimeSpan? timeout = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = _consoleEncoding,
            StandardErrorEncoding = _consoleEncoding
        };
        foreach (var a in arguments) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        process.Start();

        // читаем оба потока сразу, иначе процесс может встать на полном буфере
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? DefaultTimeout);

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            if (ct.IsCancellationRequested) throw;
            return new CommandResult(-1, string.Empty, TimedOut: true);
        }

        var output = (await stdoutTask + Environment.NewLine + await stderrTask).Trim();
        return new CommandResult(process.ExitCode, output, TimedOut: false);
    }
}
