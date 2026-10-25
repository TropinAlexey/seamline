using System.Reflection;
using NetArchTest.Rules;
using Xunit;

namespace Seamline.ArchTests;

// ADR-0004: only Trading has an outbox. With UseBusOutbox() the scoped
// IPublishEndpoint writes into TradingDbContext's outbox, so a publish from
// any other module is lost silently unless that module also happens to call
// SaveChanges on TradingDbContext. ADR-0037, 0038 and 0040 each hit this and
// moved the publish into Trading. A module that genuinely needs to publish
// gets its own outbox first (ADR-0004) and is then removed from this list.
public class PublishingOwnershipTests
{
    private static readonly string[] NonPublishingModules =
    [
        "Reference", "MarketData", "Risk", "Settlement", "Inventory", "Identity", "Audit"
    ];

    // Prefix match: IPublishEndpoint also covers IPublishEndpointProvider,
    // ISendEndpoint covers ISendEndpointProvider. ConsumeContext.Publish
    // compiles to a call on IPublishEndpoint, so consumers are covered too.
    private static readonly string[] PublishingApis =
    [
        "MassTransit.IPublishEndpoint", "MassTransit.ISendEndpoint", "MassTransit.IBus"
    ];

    public static IEnumerable<object[]> Modules =>
        NonPublishingModules.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(Modules))]
    public void Only_Trading_publishes_integration_events(string moduleName)
    {
        var assembly = Assembly.Load($"Seamline.Modules.{moduleName}");

        var result = Types.InAssembly(assembly)
            .Should()
            .NotHaveDependencyOnAny(PublishingApis)
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"{moduleName} publishes through MassTransit, but only Trading has an outbox (ADR-0004); " +
            "the message would go to TradingDbContext's outbox and be lost without its SaveChanges: " +
            string.Join(", ", result.FailingTypeNames ?? []));
    }
}
