using CodeHealth.Cli.Input;
using NSubstitute;
using Shouldly;

namespace CodeHealth.Cli.Tests.Input;

public sealed class ReferenceResolverTests
{
    private readonly IInputFileSystem files = Substitute.For<IInputFileSystem>();
    private static string Full(string path) => Path.GetFullPath(path);

    [Fact]
    public void Explicit_file_accepts_any_extension_including_generated_names()
    {
        var path = Full("reference.txt");
        files.GetAttributes(path).Returns(FileAttributes.Normal);
        var result = new ReferenceResolver(files).Resolve("reference.txt", default);
        result.IsError.ShouldBeFalse();
        result.Value.ShouldBe([path]);
        files.DidNotReceiveWithAnyArgs().EnumerateEntries(default!);
    }

    [Fact]
    public void Directories_are_recursive_filtered_sorted_and_do_not_follow_links()
    {
        var root = Full("refs");
        var child = Path.Combine(root, "child");
        files.GetAttributes(root).Returns(FileAttributes.Directory);
        files.GetAttributes(child).Returns(FileAttributes.Directory);
        var entries = new[] { "b.cs", "a.CS", "readme.md", "A.g.cs", "A.g.i.cs", "A.generated.cs", "A.Designer.cs", "bin", "obj", ".git", "link", "filelink.cs", "child" }
            .Select(name => Path.Combine(root, name)).ToArray();
        files.EnumerateEntries(root).Returns(entries);
        foreach (var name in new[] { "bin", "obj", ".git" })
            files.GetAttributes(Path.Combine(root, name)).Returns(FileAttributes.Directory);
        files.GetAttributes(Path.Combine(root, "link")).Returns(FileAttributes.Directory | FileAttributes.ReparsePoint);
        files.GetAttributes(Path.Combine(root, "filelink.cs")).Returns(FileAttributes.ReparsePoint);
        var nested = Path.Combine(child, "c.cs");
        files.EnumerateEntries(child).Returns([nested]);

        var result = new ReferenceResolver(files).Resolve(root, default);
        result.IsError.ShouldBeFalse();
        result.Value.ShouldBe(new[] { Path.Combine(root, "a.CS"), Path.Combine(root, "b.cs"), nested }.Order(StringComparer.Ordinal));
        files.Received(2).EnumerateEntries(Arg.Any<string>());
    }

    [Fact]
    public void Missing_and_unreadable_scopes_return_cataloged_errors()
    {
        var root = Full("missing");
        files.GetAttributes(root).Returns(_ => throw new FileNotFoundException());
        new ReferenceResolver(files).Resolve(root, default).FirstError.Code.ShouldBe("input.file_not_found");
        var denied = Full("denied");
        files.GetAttributes(denied).Returns(FileAttributes.Directory);
        files.EnumerateEntries(denied).Returns(_ => throw new UnauthorizedAccessException());
        new ReferenceResolver(files).Resolve(denied, default).FirstError.Code.ShouldBe("input.read_failed");
    }

    [Fact]
    public void Empty_directory_is_valid_but_symlink_directory_is_rejected()
    {
        var root = Full("refs");
        files.GetAttributes(root).Returns(FileAttributes.Directory);
        files.EnumerateEntries(root).Returns([]);
        new ReferenceResolver(files).Resolve(root, default).Value.ShouldBeEmpty();
        files.GetAttributes(root).Returns(FileAttributes.Directory | FileAttributes.ReparsePoint);
        new ReferenceResolver(files).Resolve(root, default).FirstError.Code.ShouldBe("arguments.invalid");
    }

    [Fact]
    public void Cancellation_is_not_an_access_error()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Should.Throw<OperationCanceledException>(() => new ReferenceResolver(files).Resolve("refs", cancellation.Token));
    }
}
