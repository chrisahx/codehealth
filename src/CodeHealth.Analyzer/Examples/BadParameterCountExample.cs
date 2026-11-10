namespace CodeHealth.Analyzer.Examples;

// Intentionally parameter-heavy demo, not production analysis logic.
// Analyze this file to see 4 parameters with complexity 1.
internal static class BadParameterCountExample
{
    internal static decimal CalculateTotal(decimal unitPrice, int quantity, decimal shippingFee, decimal discount)
    {
        return unitPrice * quantity + shippingFee - discount;
    }
}
