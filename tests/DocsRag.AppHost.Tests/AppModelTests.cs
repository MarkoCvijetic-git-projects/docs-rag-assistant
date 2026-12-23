using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocsRag.AppHost.Tests;

/// <summary>
/// Checks the local topology from SPEC §5.1 as Aspire sees it: resource names, emulators and references.
/// BuildAsync() creates the model and validates it (e.g. duplicate resource names), but nothing is started.
/// </summary>
public class AppModelTests
{
    // The AppHost has top-level statements, so its entry point is the compiler-generated "Program" class.
    private static readonly Type AppHostEntryPoint =
        Type.GetType("Program, DocsRag.AppHost", throwOnError: true)!;

    [Fact]
    public async Task Model_ContainsEveryResourceOfTheLocalTopology()
    {
        await using var app = await BuildAppAsync();
        var model = app.Services.GetRequiredService<DistributedApplicationModel>();

        string[] expected =
        [
            "api", "ingestion",
            "storage", "documents-blob",
            "messaging", "ingestion-queue",
            "cosmos", "docsrag", "cosmos-documents", "cosmos-conversations",
            "openai", "search",
        ];

        var names = model.Resources.Select(r => r.Name).ToHashSet();
        Assert.All(expected, name => Assert.Contains(name, names));
    }

    [Theory]
    [InlineData("storage")]
    [InlineData("messaging")]
    [InlineData("cosmos")]
    public async Task AzureServicesWithAnEmulator_RunAsEmulatorLocally(string resourceName)
    {
        await using var app = await BuildAppAsync();
        var resource = GetResource(app, resourceName);

        // RunAsEmulator() adds an EmulatorResourceAnnotation (and a container image) to the Azure resource.
        Assert.Contains(resource.Annotations, a => a is EmulatorResourceAnnotation);
    }

    [Theory]
    [InlineData("api")]
    [InlineData("ingestion")]
    public async Task Services_ReferenceStorageQueueDatabaseAndAzureAi(string serviceName)
    {
        await using var app = await BuildAppAsync();
        var service = GetResource(app, serviceName);

        // WithReference(x) is recorded as a "Reference" relationship (also drawn in the dashboard graph).
        var references = service.Annotations
            .OfType<ResourceRelationshipAnnotation>()
            .Where(r => r.Type == "Reference")
            .Select(r => r.Resource.Name)
            .ToHashSet();

        Assert.Superset(new HashSet<string> { "documents-blob", "ingestion-queue", "docsrag", "openai", "search" }, references);
    }

    [Fact]
    public async Task Ingestion_GetsTheQueueConnectionUnderTheNameItsTriggersUse()
    {
        await using var app = await BuildAppAsync();

        // Publish mode gives the names without waiting for the emulators to have a port.
        var configuration = await ExecutionConfigurationBuilder.Create(GetResource(app, "ingestion"))
            .WithEnvironmentVariablesConfig()
            .BuildAsync(new DistributedApplicationExecutionContext(DistributedApplicationOperation.Publish), NullLogger.Instance, TestContext.Current.CancellationToken);

        // The Functions host reads "<connection>" or "<connection>__fullyQualifiedNamespace" (IngestionFunctions.cs).
        Assert.Contains(configuration.EnvironmentVariables.Select(v => v.Key), name => name is "ingestion-queue" or "ingestion-queue__fullyQualifiedNamespace");
    }

    private static async Task<DistributedApplication> BuildAppAsync()
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(
            AppHostEntryPoint, TestContext.Current.CancellationToken);
        return await builder.BuildAsync(TestContext.Current.CancellationToken);
    }

    private static IResource GetResource(DistributedApplication app, string name) =>
        app.Services.GetRequiredService<DistributedApplicationModel>().Resources.Single(r => r.Name == name);
}
