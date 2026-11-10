using System.Text;

namespace CodeHealth.Analyzer.Examples;

// Intentionally duplicated demo, not production analysis logic.
// Analyze this file to see a duplicate group spanning both method bodies.
internal static class BadDuplicationExample
{
    internal static string BuildOrderChecklist()
    {
        var report = new StringBuilder();
        report.AppendLine("Confirm the recipient.");
        report.AppendLine("Validate the address.");
        report.AppendLine("Check the requested items.");
        report.AppendLine("Verify the delivery date.");
        report.AppendLine("Record the confirmation.");
        report.AppendLine("Notify the recipient.");
        return report.ToString();
    }

    internal static string BuildInvoiceChecklist()
    {
        // Comments and different function names do not prevent an exact body match.
        var report = new StringBuilder();
        report.AppendLine("Confirm the recipient.");
        report.AppendLine("Validate the address.");
        report.AppendLine("Check the requested items.");
        report.AppendLine("Verify the delivery date.");
        report.AppendLine("Record the confirmation.");
        report.AppendLine("Notify the recipient.");
        return report.ToString();
    }
}
