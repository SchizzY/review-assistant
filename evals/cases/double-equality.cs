public static class DiscountRules
{
    public static bool IsThirtyPercentOff(double original, double paid)
    {
        double discount = (original - paid) / original;
        return discount == 0.3;
    }
}
