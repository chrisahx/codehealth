namespace CodeHealth.Analyzer.Examples;

// Intentionally branch-heavy demo, not production analysis logic.
// Analyze this file to see complexity 7, a warning, and lookup guidance.
internal static class BadComplexityExample
{
    internal static int GetHandlingFee(string service)
    {
        if (service == "standard")
            return 5;
        if (service == "express")
            return 10;
        if (service == "overnight")
            return 20;
        if (service == "international")
            return 30;
        if (service == "freight")
            return 40;
        if (service == "special")
            return 50;

        return 0;
    }
}
