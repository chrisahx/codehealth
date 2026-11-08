using System.Reflection;
using System.Text.RegularExpressions;
using CodeHealth.Cli.Commands;
using CodeHealth.Cli.Infrastructure;
using NetArchTest.Rules;
using Shouldly;
using Spectre.Console.Cli;

namespace CodeHealth.ArchitectureTests;

public sealed class ArchitectureTests
{
    private static readonly Assembly Cli = typeof(CliApplication).Assembly;
    private static readonly Assembly Analyzer = Assembly.Load("CodeHealth.Analyzer");

    [Fact]
    public void Analyzer_has_no_cli_or_terminal_dependencies()
    {
        Analyzer.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain("codehealth");
        Analyzer.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain(n => n!.StartsWith("Spectre.", StringComparison.Ordinal));
        AssertRule(Types.InAssembly(Analyzer).ShouldNot()
            .HaveDependencyOnAny("CodeHealth.Cli", "Spectre.Console").GetResult());
    }

    [Theory]
    [InlineData("CodeHealth.Cli.Input", "CodeHealth.Cli.Commands", "CodeHealth.Cli.Output")]
    [InlineData("CodeHealth.Cli.Output", "CodeHealth.Cli.Commands", "CodeHealth.Cli.Input")]
    [InlineData("CodeHealth.Cli.Errors", "CodeHealth.Cli.Commands", "CodeHealth.Cli.Infrastructure")]
    public void Infrastructure_boundaries_are_respected(string source, string forbidden, string otherForbidden) =>
        AssertRule(Types.InAssembly(Cli).That().ResideInNamespace(source).ShouldNot()
            .HaveDependencyOnAny(forbidden, otherForbidden).GetResult());

    [Fact]
    public void Production_assemblies_do_not_reference_test_libraries()
    {
        foreach (var assembly in new[] { Cli, Analyzer })
        {
            assembly.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain(name =>
                name != null && new[] { "xunit", "NSubstitute", "Shouldly", "Bogus", "NetArchTest", "Spectre.Console.Testing" }
                    .Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
        }
    }

    [Fact]
    public void Commands_and_settings_follow_feature_conventions()
    {
        var commands = Cli.GetTypes().Where(t => !t.IsAbstract && typeof(ICommand).IsAssignableFrom(t)).ToArray();
        commands.ShouldNotBeEmpty();
        foreach (var command in commands)
        {
            command.Name.ShouldEndWith("Command");
            var feature = command.Name[..^"Command".Length];
            command.Namespace.ShouldBe($"CodeHealth.Cli.Commands.{feature}");
            var settings = Cli.GetType($"{command.Namespace}.{feature}Settings");
            settings.ShouldNotBeNull();
            typeof(CliSettings).IsAssignableFrom(settings).ShouldBeTrue();
            foreach (var other in commands.Where(t => t != command))
                AssertRule(Types.InAssembly(Cli).That().HaveName(command.Name).ShouldNot()
                    .HaveDependencyOn(other.FullName!).GetResult());
        }
        foreach (var settings in Cli.GetTypes().Where(t => !t.IsAbstract && typeof(CommandSettings).IsAssignableFrom(t)))
        {
            settings.Name.ShouldEndWith("Settings");
            settings.Namespace!.ShouldStartWith("CodeHealth.Cli.Commands.");
            AssertRule(Types.InAssembly(Cli).That().HaveName(settings.Name).ShouldNot()
                .HaveDependencyOnAny("CodeHealth.Cli.Input", "CodeHealth.Cli.Infrastructure", "CodeHealth.Analyzer").GetResult());
        }
    }

    [Fact]
    public void Console_and_process_exit_are_restricted_to_the_application_boundary()
    {
        var root = FindRepositoryRoot();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "CodeHealth.Cli"), "*.cs", SearchOption.AllDirectories)
                     .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin")))
        {
            var text = File.ReadAllText(file);
            Regex.IsMatch(text, @"\bEnvironment\s*\.\s*Exit\s*\(").ShouldBeFalse($"Do not terminate the process in {file}");
            if (Path.GetFileName(file) is "Program.cs" or "SystemTerminal.cs")
                continue;
            // Lightweight source guard, not a substitute for a semantic Roslyn analyzer.
            Regex.IsMatch(text, @"(?<![\w.])(?:System\.)?Console\s*\.").ShouldBeFalse($"Use ITerminal instead of Console in {file}");
        }
    }

    private static void AssertRule(TestResult result) => result.IsSuccessful.ShouldBeTrue(
        string.Join(", ", result.FailingTypeNames ?? []));

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "CodeHealth.slnx")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Cannot locate CodeHealth.slnx for source convention tests.");
    }
}
