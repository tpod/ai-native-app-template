using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.WorkOrders;

/// <summary>What a job is expected to cost, in pounds.</summary>
public sealed record Estimate : IValueObject<Estimate, decimal>
{
    public const decimal Max = 1_000_000m;
    public const int Decimals = 2;

    private Estimate(decimal value) => Value = value;

    public decimal Value { get; }

    public static OneOf<Estimate, ValidationError> Create(decimal raw)
    {
        if (raw is < 0 or > Max)
        {
            return new ValidationError("estimate.out_of_range", "The estimate is not an amount from 0 to 1,000,000 pounds.", "Give the expected cost in pounds.");
        }

        if (decimal.Round(raw, Decimals) != raw)
        {
            return new ValidationError("estimate.too_precise", "The estimate has parts of a penny.", "Round it to two decimals, such as 420.50.");
        }

        return new Estimate(raw);
    }

    public static Estimate FromTrusted(decimal value) => new(value);
}
