using System.Reflection;

namespace DocsRag.UnitTests;

/// <summary>
/// Enforces the Clean Architecture dependency rule (SPEC §5.4): Domain ← Application ← Infrastructure / Api / Functions.
/// The compiler already rejects circular project references (e.g. Domain → Application), so these tests target
/// the violations that do compile: an inner layer taking a dependency on an outer project or on infrastructure
/// packages (Azure SDKs, ASP.NET Core, OpenTelemetry), which would tie business logic to a vendor or a host.
/// </summary>
public class ArchitectureTests
{
    // Assembly name prefixes that only outer layers (Infrastructure and hosts) may use.
    private static readonly string[] InfrastructurePrefixes =
    [
        "Azure.",
        "Microsoft.Azure.",
        "Microsoft.AspNetCore.",
        "OpenTelemetry",
        "Aspire.",
    ];

    // DocsRag projects that are outer layers relative to Domain and Application.
    private static readonly string[] OuterProjects =
    [
        "DocsRag.Infrastructure",
        "DocsRag.Api",
        "DocsRag.Ingestion.Functions",
        "DocsRag.Evals",
        "DocsRag.ServiceDefaults",
    ];

    public static TheoryData<string> InnerLayers =>
    [
        typeof(Domain.AssemblyMarker).Assembly.GetName().Name!,
        typeof(Application.AssemblyMarker).Assembly.GetName().Name!,
    ];

    [Fact]
    public void Domain_DoesNotDependOnAnyOtherDocsRagProject()
    {
        var references = ReferenceNames(typeof(Domain.AssemblyMarker).Assembly);

        Assert.DoesNotContain(references, name => name.StartsWith("DocsRag.", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(InnerLayers))]
    public void InnerLayer_DoesNotDependOnOuterProjects(string assemblyName)
    {
        var references = ReferenceNames(Assembly.Load(assemblyName));

        Assert.DoesNotContain(references, OuterProjects.Contains);
    }

    [Theory]
    [MemberData(nameof(InnerLayers))]
    public void InnerLayer_DoesNotDependOnInfrastructurePackages(string assemblyName)
    {
        var references = ReferenceNames(Assembly.Load(assemblyName));

        Assert.DoesNotContain(references, name =>
            InfrastructurePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)));
    }

    // Names of the assemblies this assembly was compiled against.
    // Note: the compiler only records a reference when code actually uses a type from it.
    private static string[] ReferenceNames(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!)];
}
