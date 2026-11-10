using System.Text;

namespace CodeHealth.Analyzer.Examples;

// Intentionally long demo, not production analysis logic.
// Analyze this file to see 31 body code lines, complexity 1, and 1 parameter.
// Only line count exceeds its default target; comments and blank lines do not count.
internal static class BadFunctionLineCountExample
{
    internal static string BuildReleaseChecklist(string releaseName)
    {
        var report = new StringBuilder();

        // Release overview.
        report.AppendLine($"Release checklist: {releaseName}");
        report.AppendLine("==============================");
        report.AppendLine("Preparation");
        report.AppendLine("Confirm the release owner.");
        report.AppendLine("Confirm the release date.");
        report.AppendLine("Review the planned scope.");
        report.AppendLine("Review outstanding issues.");
        report.AppendLine("Update the release notes.");
        report.AppendLine("Confirm dependency versions.");

        // Verification tasks could be a separate cohesive operation.
        report.AppendLine("Verification");
        report.AppendLine("Run the unit tests.");
        report.AppendLine("Run the integration tests.");
        report.AppendLine("Review analysis findings.");
        report.AppendLine("Check supported platforms.");
        report.AppendLine("Verify installation instructions.");
        report.AppendLine("Verify configuration examples.");
        report.AppendLine("Review public API changes.");
        report.AppendLine("Confirm backward compatibility.");
        report.AppendLine("Record known limitations.");

        // Deployment tasks could be another cohesive operation.
        report.AppendLine("Deployment");
        report.AppendLine("Prepare the release artifacts.");
        report.AppendLine("Verify artifact checksums.");
        report.AppendLine("Confirm deployment access.");
        report.AppendLine("Prepare rollback instructions.");
        report.AppendLine("Publish the release artifacts.");
        report.AppendLine("Perform a smoke test.");
        report.AppendLine("Monitor application health.");
        report.AppendLine("Notify release stakeholders.");
        report.AppendLine("Archive the completed checklist.");

        return report.ToString();
    }
}
