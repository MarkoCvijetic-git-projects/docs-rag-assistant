namespace DocsRag.Domain;

/// <summary>
/// Gives code (DI scanning, architecture tests) a stable handle on this assembly
/// via <c>typeof(AssemblyMarker).Assembly</c>, without depending on any real type.
/// </summary>
public static class AssemblyMarker;
