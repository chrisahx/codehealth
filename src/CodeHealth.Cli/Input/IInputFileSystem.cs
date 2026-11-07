namespace CodeHealth.Cli.Input;

public interface IInputFileSystem
{
    TextReader OpenText(string path);
}

public sealed class InputFileSystem : IInputFileSystem
{
    public TextReader OpenText(string path) => File.OpenText(path);
}
