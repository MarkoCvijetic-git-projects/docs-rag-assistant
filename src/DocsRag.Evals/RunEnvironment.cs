using System.Diagnostics;
using DocsRag.Domain.Documents;

namespace DocsRag.Evals;

/// <summary>Command-line options, environment variables and git state shared by the eval commands.</summary>
public sealed class RunEnvironment(string[] args)
{
    public string? Option(string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    /// <summary>Every value of an option that may be given several times, e.g. <c>--dataset a --dataset b</c>.</summary>
    public IReadOnlyList<string> Options(string name) =>
        args.Select((arg, i) => (arg, i))
            .Where(x => x.arg == name && x.i + 1 < args.Length)
            .Select(x => args[x.i + 1])
            .ToList();

    public bool Flag(string name) => args.Contains(name);

    public static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Set the {name} environment variable.");

    public static string Variable(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;

    /// <summary>Maps document IDs back to corpus paths, so reports show file names instead of GUIDs.</summary>
    public static Dictionary<string, string> CorpusDocumentNames(string corpusRoot) =>
        Directory.Exists(corpusRoot)
            ? Directory.GetFiles(corpusRoot, "*.md", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(corpusRoot, file).Replace('\\', '/'))
                .ToDictionary(DocumentId.FromName, name => name)
            : [];

    public static (string Commit, bool Dirty) GitState()
    {
        try
        {
            return (Git("rev-parse --short=12 HEAD"), Git("status --porcelain").Length > 0);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return ("unknown", false);
        }

        static string Git(string arguments)
        {
            using var process = Process.Start(new ProcessStartInfo("git", arguments) { RedirectStandardOutput = true })
                ?? throw new InvalidOperationException("git did not start.");
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {arguments} failed.");
        }
    }
}
