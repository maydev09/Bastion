using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Bastion.Modules.Housing.Infrastructure.Osm;

// Runs osmium (osmium-tool) as its own process, with the arguments passed one by one (no shell). Command: "osmium" in the
// image, scripts/osmium.sh elsewhere, which runs the image's own osmium in Docker (one version everywhere, see the
// Dockerfile); paths must then lie inside the repository.
public sealed class Osmium(string command, string workingDirectory)
{
    // Its standard output, whole (short answers such as fileinfo).
    public async Task<string> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var output = new StringBuilder();
        await foreach (var line in ReadLinesAsync(arguments, cancellationToken))
        {
            output.AppendLine(line);
        }

        return output.ToString();
    }

    // Its standard output line by line, read while osmium writes it (an export of Poland is about a gigabyte).
    public async IAsyncEnumerable<string> ReadLinesAsync(
        IReadOnlyList<string> arguments, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(command)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        var errors = new StringBuilder();
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (errors)
                {
                    errors.AppendLine(e.Data);
                }
            }
        };

        try
        {
            process.Start();
        }
        catch (Win32Exception e)
        {
            throw new OsmiumException($"osmium could not be started as '{command}': {e.Message}");
        }

        process.BeginErrorReadLine();
        await using var stop = cancellationToken.Register(() => Kill(process));
        while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line)
        {
            yield return line;
        }

        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            string message;
            lock (errors)
            {
                message = errors.ToString().Trim();
            }

            throw new OsmiumException($"osmium {arguments[0]} ended with exit code {process.ExitCode}: {message}");
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // It has already ended.
        }
    }
}
