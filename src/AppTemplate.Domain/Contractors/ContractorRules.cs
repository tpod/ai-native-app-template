using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Contractors;

/// <summary>The business rules about who gets a job. An example that simplifies the law, and not legal advice.</summary>
public static class ContractorRules
{
    private const string Owner = "Head of repairs";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static readonly HardRule GasRegistration = new()
    {
        Id = "contractor.gas_registration",
        Statement = "Work on gas is done only by a contractor with a gas registration that is valid on the day.",
        Owner = "Gas safety manager",
        Topic = ContractorTopics.Contractors,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.Regulation, "Gas Safety (Installation and Use) Regulations 1998, reg. 3(3)", new Uri("https://www.legislation.gov.uk/uksi/1998/2451/regulation/3"), SourceWeight.Binding, "The whole rule"),
        ],
    };

    public static readonly HardRule LiabilityInsurance = new()
    {
        Id = "contractor.liability_insurance",
        Statement = "A contractor works only with a liability insurance that is valid on the day.",
        Owner = Owner,
        Topic = ContractorTopics.Contractors,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Contractor policy, section 2", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };

    public static readonly HardRule Suspended = new()
    {
        Id = "contractor.suspended",
        Statement = "A suspended contractor gets no new jobs.",
        Owner = Owner,
        Topic = ContractorTopics.Contractors,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Contractor policy, section 5", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };

    /// <summary>Its number is the setting <see cref="ContractorSettings.OpenJobLimit"/>, for the contractor or the standard level.</summary>
    public static readonly SoftRule OpenJobs = new()
    {
        Id = "contractor.open_jobs",
        Statement = "A contractor has at most {contractor.open_job_limit:unit} open.",
        Owner = Owner,
        Topic = ContractorTopics.Contractors,
        ValidFrom = Start,
        Settings = [ContractorSettings.OpenJobLimit],
        Sources =
        [
            new(SourceType.InternalDecision, "Contractor policy, section 4", Link: null, SourceWeight.Binding, "The limit itself; the number is the setting contractor.open_job_limit"),
        ],
    };
}
