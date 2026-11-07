using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Infrastructure.Terminal;
using ErrorOr;

namespace CodeHealth.Cli.Input;

public sealed class InputResolver(ITerminal terminal, IInputFileSystem files) : IInputResolver
{
    public async Task<ErrorOr<IReadOnlyList<InputSource>>> ResolveAsync(InputRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Files.Count > 0 && request.FilesFrom is not null)
            return CliErrors.ConflictingInput;

        if (request.Files.Count > 0)
            return await ResolveFilesAsync(request.Files, cancellationToken);

        if (request.FilesFrom is not null)
        {
            var manifest = request.FilesFrom;
            try
            {
                if (manifest == "-" && !terminal.IsInputRedirected)
                    return CliErrors.MissingInput;

                // Stdin is owned by the terminal, not the resolver.
                using var ownedReader = manifest == "-" ? null : files.OpenText(manifest);
                var reader = ownedReader ?? terminal.Input;
                var paths = new List<string>();
                while (await reader.ReadLineAsync(cancellationToken).AsTask().WaitAsync(cancellationToken) is { } line)
                {
                    // Preserve spaces in filenames. Only empty lines are ignored.
                    if (line.Length > 0)
                        paths.Add(line);
                }
                return paths.Count == 0 ? CliErrors.EmptyInput : await ResolveFilesAsync(paths, cancellationToken);
            }
            catch (Exception exception) when (IsReadException(exception))
            {
                return ReadError(exception, manifest);
            }
        }

        if (!terminal.IsInputRedirected)
            return CliErrors.MissingInput;

        try
        {
            var content = await terminal.Input.ReadToEndAsync(cancellationToken).WaitAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(content))
                return CliErrors.EmptyInput;
            return new InputSource[] { new StandardInputSource(content) };
        }
        catch (Exception exception) when (IsReadException(exception))
        {
            return CliErrors.ReadFailure("stdin");
        }
    }

    private async Task<ErrorOr<IReadOnlyList<InputSource>>> ResolveFilesAsync(IEnumerable<string> paths, CancellationToken cancellationToken)
    {
        var sources = new List<InputSource>();
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var reader = files.OpenText(path);
                // Check readability without loading each source into memory.
                await reader.ReadAsync(new char[1], cancellationToken);
                sources.Add(new FileInputSource(path));
            }
            catch (Exception exception) when (IsReadException(exception))
            {
                return ReadError(exception, path);
            }
        }
        return sources;
    }

    private static bool IsReadException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static Error ReadError(Exception exception, string path) =>
        exception is FileNotFoundException or DirectoryNotFoundException
            ? CliErrors.FileNotFound(path)
            : CliErrors.ReadFailure(path);
}
