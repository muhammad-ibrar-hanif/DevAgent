using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Logging;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DevAgent.Build;

/// <summary>
/// Agent responsible for building .NET projects and capturing build results.
/// </summary>
public interface IBuildAgent
{
    /// <summary>
    /// Builds a project or solution.
    /// </summary>
    /// <param name="projectPath">Path to the project or solution file.</param>
    /// <param name="configuration">Build configuration (Debug or Release).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>BuildResult with errors, warnings, and logs.</returns>
    Task<BuildResult> BuildAsync(
        string projectPath,
        string configuration = "Debug",
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores NuGet packages for a project.
    /// </summary>
    /// <param name="projectPath">Path to project or solution.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>BuildResult indicating success or failure.</returns>
    Task<BuildResult> RestoreAsync(
        string projectPath,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cleans build artifacts.
    /// </summary>
    /// <param name="projectPath">Path to project or solution.</param>
    /// <param name="configuration">Build configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>BuildResult indicating success or failure.</returns>
    Task<BuildResult> CleanAsync(
        string projectPath,
        string configuration = "Debug",
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementation of BuildAgent using MSBuild API and dotnet CLI.
/// </summary>
public class BuildAgent : IBuildAgent
{
    private readonly ILogger<BuildAgent> _logger;

    public BuildAgent(ILogger<BuildAgent> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<BuildResult> BuildAsync(
        string projectPath,
        string configuration = "Debug",
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting build: {ProjectPath}, config: {Configuration}",
            projectPath, configuration);

        var result = new BuildResult { ProjectPath = projectPath };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // Try using dotnet CLI first (more reliable for .NET projects)
            result = await BuildWithDotnetCliAsync(projectPath, configuration, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dotnet CLI build failed, attempting MSBuild API");

            try
            {
                result = BuildWithMSBuildApi(projectPath, configuration);
            }
            catch (Exception msex)
            {
                _logger.LogError(msex, "Both build methods failed");
                result.Success = false;
                result.LogOutput = $"Build failed with exception: {msex.Message}";
                result.Errors.Add(new CompilationIssue
                {
                    Code = "BUILD_ERROR",
                    Message = msex.Message,
                    IsError = true
                });
            }
        }

        stopwatch.Stop();
        result.DurationMs = stopwatch.ElapsedMilliseconds;

        _logger.LogInformation("Build completed: {Success}, errors: {ErrorCount}, warnings: {WarningCount}",
            result.Success, result.ErrorCount, result.WarningCount);

        return result;
    }

    public async Task<BuildResult> RestoreAsync(
        string projectPath,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Restoring packages for: {ProjectPath}", projectPath);

        var result = new BuildResult { ProjectPath = projectPath };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"restore \"{projectPath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process == null)
                throw new InvalidOperationException("Failed to start dotnet process");

            await process.WaitForExitAsync(cancellationToken);

            var output = await process.StandardOutput.ReadToEndAsync();
            var errors = await process.StandardError.ReadToEndAsync();

            result.Success = process.ExitCode == 0;
            result.LogOutput = $"{output}\n{errors}";

            if (!result.Success)
            {
                result.Errors.Add(new CompilationIssue
                {
                    Code = "RESTORE_ERROR",
                    Message = errors,
                    IsError = true
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Restore failed");
            result.Success = false;
            result.LogOutput = ex.Message;
            result.Errors.Add(new CompilationIssue
            {
                Code = "RESTORE_EXCEPTION",
                Message = ex.Message,
                IsError = true
            });
        }

        stopwatch.Stop();
        result.DurationMs = stopwatch.ElapsedMilliseconds;
        return result;
    }

    public async Task<BuildResult> CleanAsync(
        string projectPath,
        string configuration = "Debug",
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Cleaning: {ProjectPath}, config: {Configuration}",
            projectPath, configuration);

        var result = new BuildResult { ProjectPath = projectPath };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"clean \"{projectPath}\" -c {configuration}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process == null)
                throw new InvalidOperationException("Failed to start dotnet process");

            await process.WaitForExitAsync(cancellationToken);

            var output = await process.StandardOutput.ReadToEndAsync();
            var errors = await process.StandardError.ReadToEndAsync();

            result.Success = process.ExitCode == 0;
            result.LogOutput = $"{output}\n{errors}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Clean failed");
            result.Success = false;
            result.LogOutput = ex.Message;
        }

        stopwatch.Stop();
        result.DurationMs = stopwatch.ElapsedMilliseconds;
        return result;
    }

    private async Task<BuildResult> BuildWithDotnetCliAsync(
        string projectPath,
        string configuration,
        CancellationToken cancellationToken)
    {
        var result = new BuildResult { ProjectPath = projectPath };

        var process = Process.Start(new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"build \"{projectPath}\" -c {configuration} --no-incremental",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });

        if (process == null)
            throw new InvalidOperationException("Failed to start dotnet process");

        await process.WaitForExitAsync(cancellationToken);

        var output = await process.StandardOutput.ReadToEndAsync();
        var errors = await process.StandardError.ReadToEndAsync();

        result.LogOutput = $"{output}\n{errors}";
        result.Success = process.ExitCode == 0;

        // Parse compiler errors and warnings
        ParseBuildOutput(result, output, errors);

        return result;
    }

    private BuildResult BuildWithMSBuildApi(string projectPath, string configuration)
    {
        var result = new BuildResult { ProjectPath = projectPath };
        var loggerCollection = new LoggerCollection();

        try
        {
            var logOutput = new StringBuilder();
            var logger = new ConsoleLogger(LoggerVerbosity.Normal, null, null, null);
            loggerCollection.AddLogger(logger);

            // Load project
            var project = ProjectCollection.GlobalProjectCollection.LoadProject(projectPath);

            // Build
            var success = project.Build(loggerCollection);

            result.Success = success;
            result.LogOutput = logOutput.ToString();

            // Extract errors from project
            if (!success && project.Items != null)
            {
                result.LogOutput += "\nBuild failed. Check project configuration.";
            }

            ProjectCollection.GlobalProjectCollection.UnloadProject(project);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MSBuild API error");
            result.Success = false;
            result.LogOutput = ex.Message;
            result.Errors.Add(new CompilationIssue
            {
                Code = "MSBUILD_ERROR",
                Message = ex.Message,
                IsError = true
            });
        }

        return result;
    }

    private void ParseBuildOutput(BuildResult result, string output, string errors)
    {
        var allOutput = $"{output}\n{errors}";

        // Pattern for C# compiler errors/warnings: "filename(line,col): error CS0001: message"
        var pattern = @"(?<file>[^(]+)\((?<line>\d+),(?<col>\d+)\):\s*(?<severity>error|warning)\s+(?<code>CS\d+):\s*(?<msg>[^\n]+)";

        foreach (Match match in Regex.Matches(allOutput, pattern, RegexOptions.Multiline))
        {
            var issue = new CompilationIssue
            {
                FilePath = match.Groups["file"].Value.Trim(),
                LineNumber = int.Parse(match.Groups["line"].Value),
                ColumnNumber = int.Parse(match.Groups["col"].Value),
                Code = match.Groups["code"].Value,
                Message = match.Groups["msg"].Value,
                IsError = match.Groups["severity"].Value == "error",
                DiagnosticText = match.Value
            };

            if (issue.IsError)
                result.Errors.Add(issue);
            else
                result.Warnings.Add(issue);
        }
    }
}
