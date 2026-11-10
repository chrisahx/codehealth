using System.Diagnostics;
using System.Text.Json;
using Shouldly;

namespace CodeHealth.Cli.IntegrationTests;

public sealed class CliProcessTests
{
    [Theory]
    [InlineData("--help")]
    [InlineData("--version")]
    public async Task Informational_commands_succeed_without_input(string option)
    {
        var result = await Run([option]);
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldNotBeEmpty();
        result.Error.ShouldBeEmpty();
        result.Output.ShouldNotContain("\u001b");
    }

    [Fact]
    public async Task Analyze_help_describes_both_input_modes()
    {
        var result = await Run(["analyze", "--help"]);
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("--files-from");
        result.Output.ShouldContain("--format");
        result.Output.ShouldContain("--language");
    }

    [Theory]
    [InlineData("unknown", "--format", "json")]
    [InlineData("analyze", "--unknown", "--format", "json")]
    [InlineData("analyze", "--files-from", "--format=json")]
    public async Task Parser_errors_follow_json_contract(params string[] arguments)
    {
        var result = await Run(arguments);
        AssertError(result, 2, "arguments.invalid");
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("42")]
    public async Task Invalid_output_format_is_usage_error_not_internal_failure(string format)
    {
        var result = await Run(["analyze", "--format", format]);
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("arguments.invalid");
        result.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task Piped_content_is_parsed_with_selected_language() =>
        AssertAnalysis(await Run(["analyze", "--language", "python", "--format", "json"], "print('hello')"), 1);

    [Theory]
    [InlineData("{", "json")]
    [InlineData("public class Example {}", "json")]
    public async Task Syntax_errors_and_mismatched_languages_are_analysis_findings(string content, string language)
    {
        var result = await Run(["analyze", "--language", language, "--format", "json"], content);
        AssertAnalysis(result, 1);
        using var document = JsonDocument.Parse(result.Output);
        document.RootElement.GetProperty("results")[0].GetProperty("analysis").GetProperty("hasErrors").GetBoolean().ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    [InlineData("42")]
    public async Task Language_is_required_and_must_be_supported(string? language)
    {
        var args = new List<string> { "analyze", "--format", "json" };
        if (language is not null)
            args.AddRange(["--language", language]);
        AssertError(await Run(args.ToArray(), "source"), 2, "arguments.invalid");
    }

    [Fact]
    public async Task Empty_pipe_returns_input_error() =>
        AssertError(await Run(["analyze", "--language=json", "--format=json"]), 2, "input.empty");

    [Fact]
    public async Task Missing_file_has_actionable_json_error() =>
        AssertError(await Run(["analyze", "does-not-exist.cs", "--language", "csharp", "--format", "json"]), 3, "input.file_not_found");

    [Fact]
    public async Task Explicit_files_and_manifest_modes_are_supported()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"codehealth-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var first = Path.Combine(directory, "file with spaces.cs");
            var second = Path.Combine(directory, "other.cs");
            await File.WriteAllTextAsync(first, "class First {}");
            await File.WriteAllTextAsync(second, "class Second {}");
            var manifest = Path.Combine(directory, "manifest.txt");
            await File.WriteAllLinesAsync(manifest, [first, second]);

            AssertAnalysis(await Run(["analyze", first, second, "--language", "csharp", "--format", "json"], "ignored pipe"), 2);
            AssertAnalysis(await Run(["analyze", "--files-from", "-", "--language", "csharp", "--format", "json"], $"{first}\n{second}\n"), 2);
            AssertAnalysis(await Run(["analyze", "--files-from", manifest, "--language", "csharp", "--format", "json"]), 2);
            AssertError(await Run(["analyze", first, "--files-from", manifest, "--language", "csharp", "--format", "json"]), 2, "input.conflict");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task No_color_human_errors_are_on_stderr()
    {
        var result = await Run(["analyze", "missing.cs", "--language", "csharp"]);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldContain("Hint:");
        result.Error.ShouldNotContain("\u001b");
    }

    [Fact]
    public async Task Text_results_stay_on_stdout_without_styling()
    {
        var result = await Run(["analyze", "--language", "html"], "<div>[red]hello[/]</div>");
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldBeEmpty();
        result.Output.ShouldContain("stdin (html)");
        result.Output.ShouldContain("(document");
        result.Output.ShouldNotContain("\u001b");
    }

    [Fact]
    public async Task Empty_source_file_is_valid()
    {
        var path = Path.GetTempFileName();
        try
        {
            AssertAnalysis(await Run(["analyze", path, "--language", "python", "--format", "json"]), 1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Complexity_warnings_from_stdin_or_files_remain_successful_results(bool useFile)
    {
        const string source = "class C { void M() { if(a) F(); if(b) G(); if(c) H(); if(d) I(); if(e) J(); } }";
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, source);
            var args = new List<string> { "analyze", "--language", "csharp", "--format", "json" };
            if (useFile)
                args.Add(path);
            var result = await Run(args.ToArray(), useFile ? "ignored stdin" : source);
            AssertAnalysis(result, 1);
            using var document = JsonDocument.Parse(result.Output);
            var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
            analysis.GetProperty("metricAvailabilities").EnumerateArray()
                .Single(a => a.GetProperty("metric").GetString() == "cyclomaticComplexity")
                .GetProperty("status").GetString().ShouldBe("supported");
            var function = analysis.GetProperty("functions")[0];
            function.GetProperty("metrics").GetProperty("cyclomaticComplexity").GetInt32().ShouldBe(6);
            function.GetProperty("findings")[0].GetProperty("ruleCode").GetString().ShouldBe("complexity.cyclomatic");
            function.GetProperty("findings")[0].GetProperty("suggestions").GetArrayLength().ShouldBeGreaterThan(0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(false, 4)]
    [InlineData(true, 3)]
    [InlineData(true, 4)]
    public async Task Parameter_counts_from_stdin_or_files_warn_only_above_three(bool useFile, int count)
    {
        var parameters = string.Join(", ", Enumerable.Range(0, count).Select(i => $"int p{i}"));
        var source = $"class C {{ void M({parameters}) {{}} }}";
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, source);
            var args = new List<string> { "analyze", "--language", "csharp", "--format", "json" };
            if (useFile)
                args.Add(path);
            var result = await Run(args.ToArray(), useFile ? "ignored stdin" : source);
            AssertAnalysis(result, 1);
            using var document = JsonDocument.Parse(result.Output);
            var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
            analysis.GetProperty("metricAvailabilities").EnumerateArray()
                .Single(a => a.GetProperty("metric").GetString() == "parameterCount")
                .GetProperty("status").GetString().ShouldBe("supported");
            var function = analysis.GetProperty("functions")[0];
            function.GetProperty("metrics").GetProperty("parameterCount").GetInt32().ShouldBe(count);
            function.GetProperty("metrics").GetProperty("cyclomaticComplexity").GetInt32().ShouldBe(1);
            function.GetProperty("findings").GetArrayLength().ShouldBe(count > 3 ? 1 : 0);
            if (count > 3)
                function.GetProperty("findings")[0].GetProperty("ruleCode").GetString().ShouldBe("design.parameter-count");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Parameter_count_text_warnings_are_successful_results()
    {
        var result = await Run(["analyze", "--language", "csharp"], "void M(int a, int b, int c, int d) {}");
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldBeEmpty();
        result.Output.ShouldContain("parameter count 4");
        result.Output.ShouldContain("design.parameter-count");
        result.Output.ShouldNotContain("\u001b");
    }

    [Theory]
    [InlineData(false, 30)]
    [InlineData(false, 31)]
    [InlineData(true, 30)]
    [InlineData(true, 31)]
    public async Task Function_line_counts_from_stdin_or_files_warn_only_above_thirty(bool useFile, int count)
    {
        var source = "void M() {\n" + string.Join("\n", Enumerable.Repeat("F();", count)) + "\n}";
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, source);
            var args = new List<string> { "analyze", "--language", "csharp", "--format", "json" };
            if (useFile)
                args.Add(path);
            var result = await Run(args.ToArray(), useFile ? "ignored stdin" : source);
            AssertAnalysis(result, 1);
            using var document = JsonDocument.Parse(result.Output);
            var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
            analysis.GetProperty("metricAvailabilities").EnumerateArray()
                .Single(a => a.GetProperty("metric").GetString() == "functionLineCount")
                .GetProperty("policy").GetString().ShouldBe("csharp-function-line-count-v1");
            var function = analysis.GetProperty("functions")[0];
            function.GetProperty("metrics").GetProperty("functionLineCount").GetInt32().ShouldBe(count);
            function.GetProperty("metrics").GetProperty("cyclomaticComplexity").GetInt32().ShouldBe(1);
            function.GetProperty("metrics").GetProperty("parameterCount").GetInt32().ShouldBe(0);
            function.GetProperty("findings").GetArrayLength().ShouldBe(count > 30 ? 1 : 0);
            if (count > 30)
                function.GetProperty("findings")[0].GetProperty("ruleCode").GetString().ShouldBe("maintainability.function-line-count");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Function_line_count_text_warnings_are_successful_results()
    {
        var source = "void M() {\n" + string.Join("\n", Enumerable.Repeat("F();", 31)) + "\n}";
        var result = await Run(["analyze", "--language", "csharp"], source);
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldBeEmpty();
        result.Output.ShouldContain("function body line count 31");
        result.Output.ShouldContain("maintainability.function-line-count");
        result.Output.ShouldNotContain("\u001b");
    }

    [Fact]
    public async Task Unsupported_complexity_preserves_syntax_inspection()
    {
        var result = await Run(["analyze", "--language", "python", "--format", "json"], "def f(): return 1");
        AssertAnalysis(result, 1);
        using var document = JsonDocument.Parse(result.Output);
        var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        analysis.GetProperty("metricAvailabilities").EnumerateArray()
            .Single(a => a.GetProperty("metric").GetString() == "cyclomaticComplexity")
            .GetProperty("status").GetString().ShouldBe("unsupported");
        analysis.GetProperty("functions").GetArrayLength().ShouldBe(0);
        analysis.GetProperty("metricAvailabilities").EnumerateArray()
            .Single(a => a.GetProperty("metric").GetString() == "parameterCount")
            .GetProperty("status").GetString().ShouldBe("unsupported");
        analysis.GetProperty("metricAvailabilities").EnumerateArray()
            .Single(a => a.GetProperty("metric").GetString() == "functionLineCount")
            .GetProperty("status").GetString().ShouldBe("unsupported");
        analysis.GetProperty("syntaxTree").GetString()!.ShouldContain("function_definition");
    }

    private static void AssertAnalysis(ProcessResult result, int count)
    {
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldBeEmpty();
        result.Output.ShouldNotContain("\u001b");
        using var document = JsonDocument.Parse(result.Output);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(2);
        var results = document.RootElement.GetProperty("results");
        results.GetArrayLength().ShouldBe(count);
        foreach (var source in results.EnumerateArray())
        {
            var analysis = source.GetProperty("analysis");
            analysis.GetProperty("syntaxTree").GetString().ShouldNotBeNullOrEmpty();
            analysis.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
            analysis.GetProperty("metricAvailabilities").GetArrayLength().ShouldBe(3);
            foreach (var function in analysis.GetProperty("functions").EnumerateArray())
                function.TryGetProperty("metricAvailabilities", out _).ShouldBeFalse();
        }
    }

    private static void AssertError(ProcessResult result, int exitCode, string code)
    {
        result.ExitCode.ShouldBe(exitCode, result.Error);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldNotContain("\u001b");
        using var document = JsonDocument.Parse(result.Error);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        document.RootElement.GetProperty("errors")[0].GetProperty("code").GetString().ShouldBe(code);
    }

    private static async Task<ProcessResult> Run(string[] arguments, string input = "")
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "cli", "codehealth.dll"));
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        start.Environment["NO_COLOR"] = "1";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start CLI.");
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            return new ProcessResult(process.ExitCode, await stdout, await stderr);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }

    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
