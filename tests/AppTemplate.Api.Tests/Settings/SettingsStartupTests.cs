using AppTemplate.Api.Settings;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Settings;

public sealed class SettingsStartupTests
{
    /// <summary>The second is a zone that .NET knows and a browser does not.</summary>
    [Theory]
    [InlineData("Mars/Base")]
    [InlineData("Eastern Standard Time")]
    public async Task Start_UnknownTimeZone_FailsNamingSetting(string timeZone)
    {
        await using var factory = new ApiFactory();
        factory.Settings["Settings:TimeZone"] = timeZone;

        Should.Throw<OptionsValidationException>(() => factory.Services).Message.ShouldContain("Settings:TimeZone");
    }

    [Fact]
    public async Task Start_DuplicateSettingName_FailsNamingIt()
    {
        await using var factory = new ApiFactory();
        factory.ConfigureTestServices = services =>
        {
            TestSettings.Register(services);
            services.Configure<SettingCatalogOptions>(o => o.Types.Add(typeof(DuplicateSettings)));
        };

        Should.Throw<OptionsValidationException>(() => factory.Services).Message.ShouldContain("test.limit");
    }

    [Fact]
    public async Task Start_UnitTooLongToStore_FailsNamingSetting()
    {
        await using var factory = new ApiFactory();
        factory.ConfigureTestServices = services =>
            services.Configure<SettingCatalogOptions>(o => o.Types.Add(typeof(LongUnitSettings)));

        Should.Throw<OptionsValidationException>(() => factory.Services).Message.ShouldContain("test.long_unit");
    }

    private static class LongUnitSettings
    {
        public static readonly Setting<int> Limit = new()
        {
            Name = "test.long_unit", Label = "Long", Description = "D", Unit = new string('u', 51), Owner = "O", Topic = TestSettings.Topic, Default = 1,
        };
    }

    private static class DuplicateSettings
    {
        public static readonly Setting<int> Limit = new()
        {
            Name = "test.limit", Label = "Again", Description = "D", Unit = "", Owner = "O", Topic = TestSettings.Topic, Default = 1,
        };
    }
}
