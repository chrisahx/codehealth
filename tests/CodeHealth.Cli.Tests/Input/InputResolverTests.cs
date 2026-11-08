using Bogus;
using CodeHealth.Cli.Infrastructure.Terminal;
using CodeHealth.Cli.Input;
using NSubstitute;
using Shouldly;

namespace CodeHealth.Cli.Tests.Input;

public sealed class InputResolverTests
{
    private readonly IInputFileSystem files = Substitute.For<IInputFileSystem>();

    [Fact]
    public async Task Terminal_without_input_returns_actionable_error()
    {
        var result = await Resolve(new TestTerminal(redirected: false));
        result.FirstError.Code.ShouldBe("input.required");
        result.FirstError.Metadata!["hint"].ShouldNotBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\t")]
    public async Task Empty_redirected_content_is_rejected(string content)
    {
        (await Resolve(new TestTerminal(content))).FirstError.Code.ShouldBe("input.empty");
    }

    [Fact]
    public async Task Redirected_content_is_preserved()
    {
        var content = new Faker { Random = new Randomizer(42) }.Lorem.Paragraph();
        var result = await Resolve(new TestTerminal(content));
        result.IsError.ShouldBeFalse();
        result.Value.Single().ShouldBeOfType<StandardInputSource>().Content.ShouldBe(content);
    }

    [Fact]
    public async Task Explicit_files_take_precedence_over_redirected_input()
    {
        files.OpenText("File With Spaces.cs").Returns(new StringReader("source"));
        var terminal = Substitute.For<ITerminal>();
        terminal.IsInputRedirected.Returns(true);
        var result = await Resolve(terminal, ["File With Spaces.cs"]);
        result.Value.Single().ShouldBe(new FileInputSource("File With Spaces.cs"));
        _ = terminal.DidNotReceive().Input;
    }

    [Fact]
    public async Task Conflicting_explicit_modes_are_rejected_before_reading()
    {
        var result = await Resolve(new TestTerminal(), ["File.cs"], "manifest");
        result.FirstError.Code.ShouldBe("input.conflict");
        files.DidNotReceiveWithAnyArgs().OpenText(default!);
    }

    [Fact]
    public async Task Stdin_manifest_preserves_spaces_and_ignores_empty_lines()
    {
        files.OpenText(Arg.Any<string>()).Returns(_ => new StringReader("source"));
        var result = await Resolve(new TestTerminal("one.cs\r\n\nfile with spaces.cs\n"), manifest: "-");
        result.Value.ShouldBe(new InputSource[] { new FileInputSource("one.cs"), new FileInputSource("file with spaces.cs") });
    }

    [Fact]
    public async Task File_manifest_is_used_instead_of_stdin()
    {
        files.OpenText("manifest").Returns(new StringReader("one.cs\n"));
        files.OpenText("one.cs").Returns(new StringReader("source"));
        var result = await Resolve(new TestTerminal("ignored"), manifest: "manifest");
        result.Value.Single().ShouldBe(new FileInputSource("one.cs"));
    }

    [Fact]
    public async Task Empty_manifest_is_rejected()
    {
        (await Resolve(new TestTerminal("\n"), manifest: "-")).FirstError.Code.ShouldBe("input.empty");
    }

    [Fact]
    public async Task Stdin_manifest_without_redirection_does_not_prompt()
    {
        (await Resolve(new TestTerminal(redirected: false), manifest: "-")).FirstError.Code.ShouldBe("input.required");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Missing_source_or_manifest_has_target(bool manifest)
    {
        files.OpenText("missing").Returns(_ => throw new FileNotFoundException());
        var result = await Resolve(new TestTerminal(), manifest ? [] : ["missing"], manifest ? "missing" : null);
        result.FirstError.Code.ShouldBe("input.file_not_found");
        result.FirstError.Metadata!["target"].ShouldBe("missing");
    }

    [Fact]
    public async Task Permission_failure_has_stable_error()
    {
        files.OpenText("private.cs").Returns(_ => throw new UnauthorizedAccessException());
        (await Resolve(new TestTerminal(), ["private.cs"])).FirstError.Code.ShouldBe("input.read_failed");
    }

    [Fact]
    public async Task Cancellation_is_not_converted_to_read_error()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new InputResolver(new TestTerminal("text"), files).ResolveAsync(new InputRequest([], null), cancellation.Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_stops_waiting_for_an_open_stdin_pipe(bool manifest)
    {
        var terminal = Substitute.For<ITerminal>();
        terminal.IsInputRedirected.Returns(true);
        var reader = new PendingReader();
        terminal.Input.Returns(reader);
        using var cancellation = new CancellationTokenSource();
        var pending = new InputResolver(terminal, files).ResolveAsync(
            new InputRequest([], manifest ? "-" : null), cancellation.Token);
        cancellation.Cancel();
        try
        {
            await Should.ThrowAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            reader.Complete();
        }
    }

    [Fact]
    public async Task Stdin_read_failure_is_not_an_internal_error()
    {
        var terminal = Substitute.For<ITerminal>();
        terminal.IsInputRedirected.Returns(true);
        terminal.Input.Returns(_ => throw new IOException("pipe failed"));
        (await Resolve(terminal)).FirstError.Code.ShouldBe("input.read_failed");
    }

    private sealed class PendingReader : TextReader
    {
        private readonly TaskCompletionSource<string> content = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override Task<string> ReadToEndAsync(CancellationToken cancellationToken) => content.Task;
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) => new(ReadLinePending());
        private async Task<string?> ReadLinePending() => await content.Task;
        public void Complete() => content.TrySetResult("");
    }

    private Task<ErrorOr.ErrorOr<IReadOnlyList<InputSource>>> Resolve(ITerminal terminal, string[]? paths = null, string? manifest = null) =>
        new InputResolver(terminal, files).ResolveAsync(new InputRequest(paths ?? [], manifest), CancellationToken.None);
}
