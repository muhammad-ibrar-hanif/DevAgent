using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace DevAgent.Build;

/// <summary>
/// Agent responsible for reviewing code quality and detecting issues.
/// </summary>
public interface IReviewAgent
{
    /// <summary>
    /// Reviews code files for quality issues.
    /// </summary>
    /// <param name="projectPath">Path to project directory.</param>
    /// <param name="filePaths">Specific files to review (if null, reviews all .cs files).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>CodeReviewResult with all findings.</returns>
    Task<CodeReviewResult> ReviewCodeAsync(
        string projectPath,
        List<string>? filePaths = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs static analysis on specific code.
    /// </summary>
    /// <param name="code">Source code to analyze.</param>
    /// <param name="filePath">File path for context.</param>
    /// <returns>List of findings.</returns>
    List<ReviewFinding> AnalyzeCode(string code, string filePath);
}

/// <summary>
/// Roslyn-based code analyzer that detects various issues.
/// </summary>
public class RoslynAnalyzer
{
    private static readonly string[] DeadCodePatterns = new[]
    {
        @"public\s+\w+\s+\w+\s*\(\s*\)\s*{\s*(?:return|throw)\s+.*;?\s*}",  // Single-line methods
        @"private\s+\w+\s+\w+\s*;",  // Unused private fields
    };

    private static readonly string[] SecurityPatterns = new[]
    {
        @"SELECT\s+.*\s+FROM\s+.*\s+WHERE\s+.*\+",  // String concatenation in SQL
        @"ExecuteCommand\s*\(\s*\$",  // String interpolation in SQL
        @"new\s+SqlCommand\s*\(\s*\$",  // SQL injection risk
    };

    private static readonly string[] NullabilityPatterns = new[]
    {
        @"\w+\?\.\w+\s*==\s*null",  // Redundant null check on nullable
        @"if\s*\(\s*\w+\s*!=\s*null\s*\)\s*{[^}]*\w+\.",  // Null check followed by use
    };

    public static List<ReviewFinding> AnalyzeWithRoslyn(string code, string filePath)
    {
        var findings = new List<ReviewFinding>();
        var tree = CSharpSyntaxTree.ParseText(code);
        var root = tree.GetCompilationUnitSyntax();

        // Analyzer 1: Dead code
        findings.AddRange(AnalyzeDeadCode(root, filePath));

        // Analyzer 2: Unused variables
        findings.AddRange(AnalyzeUnusedVariables(root, filePath));

        // Analyzer 3: Nullability
        findings.AddRange(AnalyzeNullability(root, filePath));

        // Analyzer 4: Async/await misuse
        findings.AddRange(AnalyzeAsyncAwait(root, filePath));

        // Analyzer 5: Exception handling
        findings.AddRange(AnalyzeExceptionHandling(root, filePath));

        // Analyzer 6: Naming conventions
        findings.AddRange(AnalyzeNamingConventions(root, filePath));

        // Analyzer 7: SOLID violations
        findings.AddRange(AnalyzeSolidViolations(root, filePath));

        // Analyzer 8: Performance issues
        findings.AddRange(AnalyzePerformanceIssues(root, filePath));

        return findings;
    }

    private static List<ReviewFinding> AnalyzeDeadCode(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Look for empty methods
        var emptyMethods = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Where(m => m.Body?.Statements.Count == 0)
            .ToList();

        foreach (var method in emptyMethods)
        {
            findings.Add(new ReviewFinding
            {
                FilePath = filePath,
                LineNumber = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                ColumnNumber = method.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                Severity = ReviewSeverity.Warning,
                Category = IssueCategory.DeadCode,
                RuleId = "DEAD001",
                RuleName = "Empty Method",
                Message = $"Method '{method.Identifier.ValueText}' has no implementation.",
                CodeSnippet = method.ToString()[..Math.Min(50, method.ToString().Length)],
                CanAutoFix = false
            });
        }

        // Look for unreachable code
        var tryBlocks = root.DescendantNodes()
            .OfType<TryStatementSyntax>()
            .ToList();

        foreach (var tryBlock in tryBlocks)
        {
            if (tryBlock.Catches.Count > 0)
            {
                var lastCatch = tryBlock.Catches.Last();
                if (lastCatch.Declaration?.Type.ToString() == "Exception")
                {
                    if (tryBlock.Finally == null)
                    {
                        findings.Add(new ReviewFinding
                        {
                            FilePath = filePath,
                            LineNumber = tryBlock.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                            ColumnNumber = tryBlock.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                            Severity = ReviewSeverity.Info,
                            Category = IssueCategory.DeadCode,
                            RuleId = "DEAD002",
                            RuleName = "Catch-All Without Finally",
                            Message = "Generic 'catch (Exception)' should have finally block.",
                            CanAutoFix = false
                        });
                    }
                }
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzeUnusedVariables(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Look for unused local variables
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>();
        foreach (var method in methods)
        {
            var variables = method.DescendantNodes()
                .OfType<VariableDeclaratorSyntax>()
                .ToList();

            foreach (var variable in variables)
            {
                var name = variable.Identifier.ValueText;
                if (name.StartsWith("_") || name == "discard") continue;

                // Simple heuristic: check if name appears in method body
                var methodBody = method.Body?.ToString() ?? "";
                if (!Regex.IsMatch(methodBody, @"\b" + Regex.Escape(name) + @"\b"))
                {
                    findings.Add(new ReviewFinding
                    {
                        FilePath = filePath,
                        LineNumber = variable.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                        ColumnNumber = variable.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                        Severity = ReviewSeverity.Warning,
                        Category = IssueCategory.DeadCode,
                        RuleId = "UNUSED001",
                        RuleName = "Unused Variable",
                        Message = $"Variable '{name}' is declared but never used.",
                        CodeSnippet = variable.ToString(),
                        CanAutoFix = true,
                        SuggestedFix = "Remove the variable declaration or prefix with '_'"
                    });
                }
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzeNullability(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Look for potential null dereferences
        var invocations = root.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .ToList();

        foreach (var invocation in invocations)
        {
            var expr = invocation.Expression.ToString();
            if (expr.Contains("?."))
            {
                // Check if it's assigned to non-nullable
                var parent = invocation.Parent;
                var assignment = parent as AssignmentExpressionSyntax;
                if (assignment != null && !assignment.Left.ToString().EndsWith("?"))
                {
                    findings.Add(new ReviewFinding
                    {
                        FilePath = filePath,
                        LineNumber = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                        ColumnNumber = invocation.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                        Severity = ReviewSeverity.Warning,
                        Category = IssueCategory.NullabilityIssue,
                        RuleId = "NULL001",
                        RuleName = "Nullable-To-NonNullable Assignment",
                        Message = "Assigning potentially null value to non-nullable variable.",
                        CodeSnippet = assignment.ToString()[..Math.Min(60, assignment.ToString().Length)],
                        CanAutoFix = false
                    });
                }
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzeAsyncAwait(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Look for async methods that don't await anything
        var asyncMethods = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Where(m => m.Modifiers.Any(mod => mod.ValueText == "async"))
            .ToList();

        foreach (var method in asyncMethods)
        {
            var hasAwait = method.DescendantNodes()
                .OfType<AwaitExpressionSyntax>()
                .Any();

            if (!hasAwait)
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = method.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Warning,
                    Category = IssueCategory.AsyncMisuse,
                    RuleId = "ASYNC001",
                    RuleName = "Async Without Await",
                    Message = $"Async method '{method.Identifier.ValueText}' has no await expression.",
                    CodeSnippet = $"async {method.ReturnType} {method.Identifier.ValueText}()",
                    CanAutoFix = false,
                    SuggestedFix = "Remove 'async' modifier if method doesn't need to be asynchronous"
                });
            }
        }

        // Look for sync-over-async pattern
        var callExpressions = root.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .ToList();

        foreach (var call in callExpressions)
        {
            var callText = call.ToString();
            if (callText.Contains(".Result") || callText.Contains(".Wait()"))
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = call.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Critical,
                    Category = IssueCategory.AsyncMisuse,
                    RuleId = "ASYNC002",
                    RuleName = "Sync-Over-Async Anti-Pattern",
                    Message = "Using .Result or .Wait() on async method causes deadlock.",
                    CodeSnippet = callText,
                    CanAutoFix = false
                });
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzeExceptionHandling(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Look for catch-all with no action
        var catchBlocks = root.DescendantNodes()
            .OfType<CatchClauseSyntax>()
            .ToList();

        foreach (var catchBlock in catchBlocks)
        {
            var statements = catchBlock.Block?.Statements.Count ?? 0;
            if (statements == 0)
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = catchBlock.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = catchBlock.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Critical,
                    Category = IssueCategory.ExceptionHandling,
                    RuleId = "EXC001",
                    RuleName = "Empty Catch Block",
                    Message = "Catch block is empty - exceptions are silently swallowed.",
                    CanAutoFix = false
                });
            }

            // Check for generic Exception catches
            if (catchBlock.Declaration?.Type.ToString() == "Exception")
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = catchBlock.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = catchBlock.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Warning,
                    Category = IssueCategory.ExceptionHandling,
                    RuleId = "EXC002",
                    RuleName = "Overly Broad Exception Catch",
                    Message = "Catch(Exception) is too broad - catch specific exceptions.",
                    CanAutoFix = false
                });
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzeNamingConventions(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Check method names (should be PascalCase)
        var methods = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .ToList();

        foreach (var method in methods)
        {
            var name = method.Identifier.ValueText;
            if (!char.IsUpper(name[0]) && method.Modifiers.Any(m => m.ValueText == "public"))
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = method.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Info,
                    Category = IssueCategory.NamingConvention,
                    RuleId = "NAME001",
                    RuleName = "Method Not PascalCase",
                    Message = $"Public method '{name}' should use PascalCase naming.",
                    CanAutoFix = true
                });
            }
        }

        // Check field names (private should be _camelCase)
        var fields = root.DescendantNodes()
            .OfType<FieldDeclarationSyntax>()
            .ToList();

        foreach (var field in fields)
        {
            var isPrivate = field.Modifiers.Any(m => m.ValueText == "private");
            foreach (var variable in field.Declaration.Variables)
            {
                var name = variable.Identifier.ValueText;
                if (isPrivate && !name.StartsWith("_"))
                {
                    findings.Add(new ReviewFinding
                    {
                        FilePath = filePath,
                        LineNumber = field.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                        ColumnNumber = field.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                        Severity = ReviewSeverity.Info,
                        Category = IssueCategory.NamingConvention,
                        RuleId = "NAME002",
                        RuleName = "Private Field Not _camelCase",
                        Message = $"Private field '{name}' should start with underscore.",
                        CanAutoFix = true,
                        SuggestedFix = $"Rename to '_{char.ToLower(name[0])}{name.Substring(1)}'"
                    });
                }
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzeSolidViolations(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Check for god classes (classes with too many methods)
        var classes = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .ToList();

        foreach (var cls in classes)
        {
            var methodCount = cls.DescendantNodes().OfType<MethodDeclarationSyntax>().Count();
            if (methodCount > 15)
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = cls.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = cls.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Warning,
                    Category = IssueCategory.SolidViolation,
                    RuleId = "SOLID001",
                    RuleName = "God Class",
                    Message = $"Class '{cls.Identifier.ValueText}' has {methodCount} methods - consider splitting.",
                    CanAutoFix = false
                });
            }

            // Check if class implements too many interfaces
            var interfaceCount = cls.BaseList?.Types.Count ?? 0;
            if (interfaceCount > 3)
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = cls.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = cls.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Info,
                    Category = IssueCategory.SolidViolation,
                    RuleId = "SOLID002",
                    RuleName = "Too Many Interfaces",
                    Message = $"Class '{cls.Identifier.ValueText}' implements {interfaceCount} interfaces.",
                    CanAutoFix = false
                });
            }
        }

        return findings;
    }

    private static List<ReviewFinding> AnalyzePerformanceIssues(CompilationUnitSyntax root, string filePath)
    {
        var findings = new List<ReviewFinding>();

        // Look for LINQ in loops
        var forLoops = root.DescendantNodes().OfType<ForStatementSyntax>().ToList();
        foreach (var loop in forLoops)
        {
            var loopBody = loop.ToString();
            if (loopBody.Contains(".Where") || loopBody.Contains(".Select") || loopBody.Contains(".FirstOrDefault"))
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = loop.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = loop.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Warning,
                    Category = IssueCategory.PerformanceRisk,
                    RuleId = "PERF001",
                    RuleName = "LINQ in Loop",
                    Message = "LINQ query inside loop can be moved outside for better performance.",
                    CanAutoFix = false
                });
            }
        }

        // Look for string concatenation in loops
        var foreachLoops = root.DescendantNodes().OfType<ForEachStatementSyntax>().ToList();
        foreach (var loop in foreachLoops)
        {
            var loopBody = loop.Statement.ToString();
            if (loopBody.Contains("+=") && loopBody.Contains("string"))
            {
                findings.Add(new ReviewFinding
                {
                    FilePath = filePath,
                    LineNumber = loop.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    ColumnNumber = loop.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
                    Severity = ReviewSeverity.Warning,
                    Category = IssueCategory.PerformanceRisk,
                    RuleId = "PERF002",
                    RuleName = "String Concatenation in Loop",
                    Message = "String concatenation in loop should use StringBuilder.",
                    CodeSnippet = loopBody[..Math.Min(60, loopBody.Length)],
                    CanAutoFix = false
                });
            }
        }

        return findings;
    }
}

/// <summary>
/// Implementation of ReviewAgent using Roslyn.
/// </summary>
public class ReviewAgent : IReviewAgent
{
    private readonly ILogger<ReviewAgent> _logger;

    public ReviewAgent(ILogger<ReviewAgent> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<CodeReviewResult> ReviewCodeAsync(
        string projectPath,
        List<string>? filePaths = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting code review: {ProjectPath}", projectPath);

        var result = new CodeReviewResult { TaskId = projectPath };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // Get files to review
            var files = filePaths ?? GetCSharpFiles(projectPath);
            result.ReviewedFiles = files;

            _logger.LogInformation("Reviewing {FileCount} files", files.Count);

            // Analyze each file
            foreach (var filePath in files)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                try
                {
                    var code = await File.ReadAllTextAsync(filePath, cancellationToken);
                    var findings = AnalyzeCode(code, filePath);
                    result.Findings.AddRange(findings);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error reviewing file: {FilePath}", filePath);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Code review failed");
        }

        stopwatch.Stop();
        result.DurationMs = stopwatch.ElapsedMilliseconds;

        _logger.LogInformation(
            "Code review completed: {TotalFindings} findings ({Critical} critical, {Warning} warnings)",
            result.TotalFindings, result.CriticalCount, result.WarningCount);

        return result;
    }

    public List<ReviewFinding> AnalyzeCode(string code, string filePath)
    {
        return RoslynAnalyzer.AnalyzeWithRoslyn(code, filePath);
    }

    private List<string> GetCSharpFiles(string projectPath)
    {
        if (!Directory.Exists(projectPath))
            return new();

        return Directory.GetFiles(projectPath, "*.cs", SearchOption.AllDirectories).ToList();
    }
}
