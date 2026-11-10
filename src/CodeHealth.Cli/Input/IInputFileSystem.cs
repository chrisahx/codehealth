namespace CodeHealth.Cli.Input;

public interface IInputFileSystem
{
    TextReader OpenText(string path);
    FileAttributes GetAttributes(string path);
    IEnumerable<string> EnumerateEntries(string directory);
}

public sealed class InputFileSystem : IInputFileSystem
{
    public TextReader OpenText(string path) => File.OpenText(path);
    public FileAttributes GetAttributes(string path) => File.GetAttributes(path);
    public IEnumerable<string> EnumerateEntries(string directory) => Directory.EnumerateFileSystemEntries(directory);
}
