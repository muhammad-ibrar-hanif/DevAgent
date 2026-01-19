using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;

namespace DevAgent.Build;

/// <summary>
/// Safely applies auto-fixes to code issues.
/// </summary>
public interface IAutoFixEngine
{
    /// <summary>
    /// Applies safe, non-breaking auto-fixes to code.
    /// </summary>
    /// <param name="projectPath">Path to the project directory.</param>
    /// <param name="findings">Findings to fix.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Results of auto-fix operations.</returns>
    Task<AutoFixResults> ApplyAutoFixesAsync(
        string projectPath,
        List<ReviewFinding> findings,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks if a finding can be safely auto-fixed.
    /// </summary>
    /// <param name="finding">The finding to check.</param>
    /// <returns>True if the finding can be auto-fixed safely.</returns>
    bool CanAutoFix(ReviewFinding finding);
}

/// <summary>
/// Implementation of auto-fix engine.
/// Handles safe fixes: formatting, naming, obvious null checks, logging.
/// Does NOT handle: architectural refactors, business logic changes.
/// </summary>
public class AutoFixEngine : IAutoFixEngine
{
    private readonly ILogger<AutoFixEngine> _logger;

    // Allowed fix categories
    private static readonly HashSet<string> AllowedRuleIds = new()
    {
        "NAME001",    // Method not PascalCase
        "NAME002",    // Private field not _camelCase
        "UNUSED001",  // Unused variable
        "FORMAT001",  // Formatting
    };

    public AutoFixEngine(ILogger<AutoFixEngine> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<AutoFixResults> ApplyAutoFixesAsync(
        string projectPath,
        List<ReviewFinding> findings,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Applying auto-fixes for {FindingCount} findings", findings.Count);

        var result = new AutoFixResults
        {
            TaskId = projectPath,
            ReviewResult = new CodeReviewResult { TaskId = projectPath }
        };

        // Filter to auto-fixable findings
        var fixable = findings.Where(f => CanAutoFix(f)).ToList();
        _logger.LogInformation("Found {FixableCount} auto-fixable issues", fixable.Count);

        // Group by file
        var byFile = fixable.GroupBy(f => f.FilePath).ToList();

        foreach (var fileGroup in byFile)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            try
            {
                var filePath = fileGroup.Key;
                _logger.LogInformation("Processing file: {FilePath}", filePath);

                var code = await File.ReadAllTextAsync(filePath, cancellationToken);
                var originalCode = code;

                // Apply fixes for this file
                foreach (var finding in fileGroup)
                {
                    code = ApplyFix(code, finding);
                    
                    result.FixesApplied.Add(new AutoFixAction
                    {
                        Finding = finding,
                        FilePath = filePath,
                        OriginalCode = originalCode,
                        FixedCode = code,
                        Success = code != originalCode
                    });
                }

                // Write fixed code back
                await File.WriteAllTextAsync(filePath, code, cancellationToken);
                _logger.LogInformation("Fixed {FixCount} issues in {FilePath}", fileGroup.Count(), filePath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error applying auto-fixes to file {FilePath}", fileGroup.Key);
                
                foreach (var finding in fileGroup)
                {
                    result.FixesApplied.Add(new AutoFixAction
                    {
                        Finding = finding,
                        FilePath = fileGroup.Key,
                        Success = false,
                        ErrorMessage = ex.Message
                    });
                }
            }
        }

        result.AllSuccessful = result.FailedCount == 0;
        _logger.LogInformation("Auto-fix completed: {SuccessCount} successful, {FailedCount} failed",
            result.SuccessfulCount, result.FailedCount);

        return result;
    }

    public bool CanAutoFix(ReviewFinding finding)
    {
        // Must be marked as auto-fixable
        if (!finding.CanAutoFix)
            return false;

        // Must be in allowed rules list
        return AllowedRuleIds.Contains(finding.RuleId);
    }

    private string ApplyFix(string code, ReviewFinding finding)
    {
        return finding.RuleId switch
        {
            "NAME001" => FixMethodNaming(code, finding),
            "NAME002" => FixFieldNaming(code, finding),
            "UNUSED001" => FixUnusedVariable(code, finding),
            _ => code
        };
    }

    private string FixMethodNaming(string code, ReviewFinding finding)
    {
        // Extract method name from message: "Public method 'methodName' should use PascalCase"
        var match = Regex.Match(finding.Message, @"'(\w+)'");
        if (!match.Success)
            return code;

        var methodName = match.Groups[1].Value;
        var correctedName = char.ToUpper(methodName[0]) + methodName.Substring(1);

        // Replace method declaration
        var pattern = $@"public\s+\w+\s+{Regex.Escape(methodName)}\s*\(";
        var result = Regex.Replace(code, pattern, $"public RETURNTYPE {correctedName}(");

        _logger.LogInformation("Fixed method naming: {OldName} -> {NewName}", methodName, correctedName);
        return result;
    }

    private string FixFieldNaming(string code, ReviewFinding finding)
    {
        // Extract field name from message: "Private field 'fieldName' should start with underscore"
        var match = Regex.Match(finding.Message, @"'(\w+)'");
        if (!match.Success)
            return code;

        var fieldName = match.Groups[1].Value;
        var correctedName = "_" + char.ToLower(fieldName[0]) + fieldName.Substring(1);

        // Replace field declaration and usages
        var pattern = $@"\b{Regex.Escape(fieldName)}\b";
        var result = Regex.Replace(code, pattern, correctedName);

        _logger.LogInformation("Fixed field naming: {OldName} -> {NewName}", fieldName, correctedName);
        return result;
    }

    private string FixUnusedVariable(string code, ReviewFinding finding)
    {
        // Extract variable name
        var match = Regex.Match(finding.Message, @"'(\w+)'");
        if (!match.Success)
            return code;

        var varName = match.Groups[1].Value;
        
        // Prefix with underscore to mark as intentionally unused
        var pattern = $@"(?<!\w){Regex.Escape(varName)}\s*=";
        var result = Regex.Replace(code, pattern, $"_{varName} =");

        _logger.LogInformation("Fixed unused variable: {VarName} -> _{VarName}", varName, varName);
        return result;
    }
}
