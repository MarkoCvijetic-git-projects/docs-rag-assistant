using System.Globalization;
using DocsRag.Evals.Answers;
using DocsRag.Evals.Retrieval;

namespace DocsRag.Evals.Experiments;

/// <summary><c>record</c>: adds one experiment to the results table in <c>docs/evals</c> (#17). Reads files only, no Azure calls.</summary>
public static class RecordCommand
{
    public static async Task<int> RunAsync(RunEnvironment env)
    {
        ArgumentNullException.ThrowIfNull(env);

        if (env.Option("--name") is not { } name
            || env.Option("--retrieval") is not { } retrievalPath
            || env.Option("--answers") is not { } answersPath)
        {
            Console.Error.WriteLine("record needs --name, --retrieval and --answers.");
            return 1;
        }

        decimal? cost = null;
        if (env.Option("--cost") is { } costText)
        {
            if (!decimal.TryParse(costText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
            {
                Console.Error.WriteLine($"--cost '{costText}' is not an amount in USD, for example 0.42.");
                return 1;
            }

            cost = parsed;
        }

        var logPath = env.Option("--log") ?? Path.Combine("docs", "evals", "README.md");
        var retrieval = RetrievalReport.FromJson(await File.ReadAllTextAsync(retrievalPath));
        var answers = AnswerReport.FromJson(await File.ReadAllTextAsync(answersPath));

        var problems = ExperimentLog.Problems(retrieval, answers);
        if (problems.Count > 0)
        {
            Console.Error.WriteLine("Not recorded:");
            foreach (var problem in problems)
            {
                Console.Error.WriteLine($"- {problem}");
            }

            return 1;
        }

        var row = ExperimentLog.Row(name, retrieval, answers, cost);
        await File.WriteAllTextAsync(logPath, ExperimentLog.Append(await File.ReadAllTextAsync(logPath), row));

        Console.WriteLine(row);
        Console.WriteLine($"Added to {logPath}");
        return 0;
    }
}
