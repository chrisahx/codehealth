namespace CodeHealth.Cli.Input;

public abstract record InputSource;
public sealed record FileInputSource(string Path) : InputSource;
public sealed record StandardInputSource(string Content) : InputSource;

public sealed record InputRequest(IReadOnlyList<string> Files, string? FilesFrom);
