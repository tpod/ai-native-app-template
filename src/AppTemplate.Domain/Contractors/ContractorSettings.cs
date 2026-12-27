using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Contractors;

public static class ContractorSettings
{
    /// <summary>A value for one contractor, which wins over the standard value.</summary>
    public static readonly SettingLevel Level = new("contractor");

    public static readonly Setting<int> OpenJobLimit = new()
    {
        Name = "contractor.open_job_limit",
        Label = "Open jobs per contractor",
        Description = "A contractor with this many open jobs gets a new one only with a reason.",
        Unit = "jobs",
        Owner = "Head of repairs",
        Topic = ContractorTopics.Contractors,
        Default = 10,
        Min = SettingBound.Of(1, "A contractor needs room for one job."),
        Max = SettingBound.Of(100, "No firm we work with has the people for more."),
        Levels = [Level],
    };
}
