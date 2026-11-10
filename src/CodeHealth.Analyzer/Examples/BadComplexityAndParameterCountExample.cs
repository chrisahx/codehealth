namespace CodeHealth.Analyzer.Examples;

// Intentionally branch-heavy and parameter-heavy demo, not production analysis logic.
// Analyze this file to see complexity 7 and 4 parameters in the same function.
internal static class BadComplexityAndParameterCountExample
{
    internal static decimal CalculateHandlingFee(string service, decimal baseFee, decimal surcharge, decimal discount)
    {
        if (service == "standard")
            return baseFee + surcharge - discount;
        if (service == "express")
            return baseFee + surcharge + 10 - discount;
        if (service == "overnight")
            return baseFee + surcharge + 20 - discount;
        if (service == "international")
            return baseFee + surcharge + 30 - discount;
        if (service == "freight")
            return baseFee + surcharge + 40 - discount;
        if (service == "special")
            return baseFee + surcharge + 50 - discount;

        return baseFee - discount;
    }
}
