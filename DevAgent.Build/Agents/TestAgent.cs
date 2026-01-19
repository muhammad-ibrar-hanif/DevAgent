using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DevAgent.Build;

/// <summary>
/// Agent responsible for running tests and capturing test results.
/// </summary>
public interface ITestAgent
{
    /// <summary>
    /// Runs tests on a test project.
    /// </summary>
    /// <param name="testProjectPath">Path to test project (.csproj).</param>
    /// <param name="filter">Optional test filter expression.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>TestResult with pass/fail counts and details.</returns>
    Task<TestResult> RunTestsAsync(
        string testProjectPath,
        string? filter = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs specific tests by name.
    /// </summary>
    /// <param name="testProjectPath">Path to test project.</param>
    /// <param name="testNames">Test names to run.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>TestResult with filtered test results.</returns>
    Task<TestResult> RunSpecificTestsAsync(
        string testProjectPath,
        List<string> testNames,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of TestAgent using dotnet test CLI.
/// </summary>
public class TestAgent : ITestAgent
{
    private readonly ILogger<TestAgent> _logger;

    public TestAgent(ILogger<TestAgent> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<TestResult> RunTestsAsync(
        string testProjectPath,
        string? filter = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Running tests: {TestProject}, filter: {Filter}",
            testProjectPath, filter ?? "none");

        var result = new TestResult { TestProjectPath = testProjectPath };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var arguments = $"test \"{testProjectPath}\" --logger \"console;verbosity=normal\" --no-build";

            if (!string.IsNullOrEmpty(filter))
            {
                arguments += $" --filter \"{filter}\"";
            }

            var process = Process.Start(new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process == null)
                throw new InvalidOperationException("Failed to start dotnet test process");

            await process.WaitForExitAsync(cancellationToken);

            var output = await process.StandardOutput.ReadToEndAsync();
            var errors = await process.StandardError.ReadToEndAsync();

            result.LogOutput = $"{output}\n{errors}";
            result.Success = process.ExitCode == 0;

            // Parse test results
            ParseTestOutput(result, output, errors);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Test execution failed");
            result.Success = false;
            result.LogOutput = ex.Message;
        }

        stopwatch.Stop();
        result.DurationMs = stopwatch.ElapsedMilliseconds;

        _logger.LogInformation(
            "Tests completed: passed={Passed}, failed={Failed}, skipped={Skipped}",
            result.PassedCount, result.FailedCount, result.SkippedCount);

        return result;
    }

    public async Task<TestResult> RunSpecificTestsAsync(
        string testProjectPath,
        List<string> testNames,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Running specific tests: {TestProject}, count: {Count}",
            testProjectPath, testNames.Count);

        var result = new TestResult { TestProjectPath = testProjectPath };

        foreach (var testName in testNames)
        {
            // Run each test with a filter
            var singleResult = await RunTestsAsync(testProjectPath, testName, cancellationToken);

            result.PassedCount += singleResult.PassedCount;
            result.FailedCount += singleResult.FailedCount;
            result.SkippedCount += singleResult.SkippedCount;
            result.FailedTests.AddRange(singleResult.FailedTests);
            result.LogOutput += singleResult.LogOutput;
            result.DurationMs += singleResult.DurationMs;
        }

        result.Success = result.FailedCount == 0;

        return result;
    }

    private void ParseTestOutput(TestResult result, string output, string errors)
    {
        var allOutput = $"{output}\n{errors}";

        // Try to find summary line: "X passed, Y failed, Z skipped"
        var summaryPattern = @"(?:Failed|Passed):\s*(\d+)\s*passed[,\s]*(\d+)\s*failed[,\s]*(\d+)\s*skipped";
        var summaryMatch = Regex.Match(allOutput, summaryPattern, RegexOptions.IgnoreCase);

        if (summaryMatch.Success)
        {
            result.PassedCount = int.Parse(summaryMatch.Groups[1].Value);
            result.FailedCount = int.Parse(summaryMatch.Groups[2].Value);
            result.SkippedCount = int.Parse(summaryMatch.Groups[3].Value);
        }
        else
        {
            // Try alternate pattern: "X test(s) passed"
            var passPattern = @"(\d+)\s+test\(s\)\s+passed";
            var passMatch = Regex.Match(allOutput, passPattern, RegexOptions.IgnoreCase);
            if (passMatch.Success)
            {
                result.PassedCount = int.Parse(passMatch.Groups[1].Value);
            }

            // Try: "X test(s) failed"
            var failPattern = @"(\d+)\s+test\(s\)\s+failed";
            var failMatch = Regex.Match(allOutput, failPattern, RegexOptions.IgnoreCase);
            if (failMatch.Success)
            {
                result.FailedCount = int.Parse(failMatch.Groups[1].Value);
            }
        }

        // Extract failed test details
        ParseFailedTests(result, allOutput);

        result.Success = result.FailedCount == 0;
    }

    private void ParseFailedTests(TestResult result, string output)
    {
        // Pattern: "FAILED TestNamespace.TestClass.TestMethod"
        var failedTestPattern = @"FAILED\s+(?<testName>[\w.]+)";

        foreach (Match match in Regex.Matches(output, failedTestPattern))
        {
            var testName = match.Groups["testName"].Value;

            // Try to extract failure message
            var messagePattern = $@"{Regex.Escape(testName)}\s+(?<msg>[^\n]+)";
            var messageMatch = Regex.Match(output, messagePattern);

            var failedTest = new FailedTest
            {
                TestName = testName,
                FailureMessage = messageMatch.Success ? messageMatch.Groups["msg"].Value : "Test failed",
                FailureType = "AssertionFailure"
            };

            // Try to extract stack trace (text after the failure line until next empty line)
            var stackTraceStart = output.IndexOf(testName, StringComparison.Ordinal);
            if (stackTraceStart >= 0)
            {
                var stackTraceEnd = output.IndexOf("\n\n", stackTraceStart, StringComparison.Ordinal);
                if (stackTraceEnd < 0) stackTraceEnd = output.Length;

                var potentialStackTrace = output[stackTraceStart..stackTraceEnd];
                var lines = potentialStackTrace.Split('\n');
                if (lines.Length > 1)
                {
                    failedTest.StackTrace = string.Join("\n", lines.Skip(1));
                }
            }

            result.FailedTests.Add(failedTest);
        }
    }
}
