using Xunit;
using Moq;
using Microsoft.Extensions.Logging;
using DevAgent.Build;

namespace DevAgent.Build.Tests;

/// <summary>
/// Tests for ReviewAgent.
/// </summary>
public class ReviewAgentTests
{
    private Mock<ILogger<ReviewAgent>> _mockLogger;
    private ReviewAgent _agent;

    public ReviewAgentTests()
    {
        _mockLogger = new Mock<ILogger<ReviewAgent>>();
        _agent = new ReviewAgent(_mockLogger.Object);
    }

    [Fact]
    public void AnalyzeCode_WithAsyncWithoutAwait_FindsIssue()
    {
        // Arrange
        var code = @"
public async Task DoSomething()
{
    return Task.CompletedTask;
}";

        // Act
        var findings = _agent.AnalyzeCode(code, "test.cs");

        // Assert
        Assert.NotEmpty(findings);
        var asyncIssue = findings.FirstOrDefault(f => f.RuleId == "ASYNC001");
        Assert.NotNull(asyncIssue);
        Assert.Equal(ReviewSeverity.Warning, asyncIssue.Severity);
        Assert.Equal(IssueCategory.AsyncMisuse, asyncIssue.Category);
    }

    [Fact]
    public void AnalyzeCode_WithEmptyMethod_FindsIssue()
    {
        // Arrange
        var code = @"
public void EmptyMethod()
{
}";

        // Act
        var findings = _agent.AnalyzeCode(code, "test.cs");

        // Assert
        Assert.NotEmpty(findings);
        var deadCodeIssue = findings.FirstOrDefault(f => f.RuleId == "DEAD001");
        Assert.NotNull(deadCodeIssue);
    }

    [Fact]
    public void AnalyzeCode_WithSyncOverAsync_FindsCriticalIssue()
    {
        // Arrange
        var code = @"
public void DoWork()
{
    var result = GetDataAsync().Result;
}

public async Task<string> GetDataAsync()
{
    return await Task.FromResult(""data"");
}";

        // Act
        var findings = _agent.AnalyzeCode(code, "test.cs");

        // Assert
        var syncOverAsync = findings.FirstOrDefault(f => f.RuleId == "ASYNC002");
        Assert.NotNull(syncOverAsync);
        Assert.Equal(ReviewSeverity.Critical, syncOverAsync.Severity);
    }

    [Fact]
    public void AnalyzeCode_WithEmptyCatchBlock_FindsCriticalIssue()
    {
        // Arrange
        var code = @"
try
{
    DoSomething();
}
catch (Exception)
{
}";

        // Act
        var findings = _agent.AnalyzeCode(code, "test.cs");

        // Assert
        var emptyCatch = findings.FirstOrDefault(f => f.RuleId == "EXC001");
        Assert.NotNull(emptyCatch);
        Assert.Equal(ReviewSeverity.Critical, emptyCatch.Severity);
    }

    [Fact]
    public void AnalyzeCode_WithLowercasePublicMethod_FindsNamingIssue()
    {
        // Arrange
        var code = @"
public class MyClass
{
    public void doSomething()
    {
    }
}";

        // Act
        var findings = _agent.AnalyzeCode(code, "test.cs");

        // Assert
        var namingIssue = findings.FirstOrDefault(f => f.RuleId == "NAME001");
        Assert.NotNull(namingIssue);
        Assert.Equal(IssueCategory.NamingConvention, namingIssue.Category);
    }

    [Fact]
    public void AnalyzeCode_WithPrivateFieldNoUnderscore_FindsNamingIssue()
    {
        // Arrange
        var code = @"
public class MyClass
{
    private string myField;
}";

        // Act
        var findings = _agent.AnalyzeCode(code, "test.cs");

        // Assert
        var namingIssue = findings.FirstOrDefault(f => f.RuleId == "NAME002");
        Assert.NotNull(namingIssue);
        Assert.Equal(IssueCategory.NamingConvention, namingIssue.Category);
    }
}

/// <summary>
/// Tests for QualityGateEvaluator.
/// </summary>
public class QualityGateEvaluatorTests
{
    private Mock<ILogger<QualityGateEvaluator>> _mockLogger;
    private QualityGateEvaluator _evaluator;

    public QualityGateEvaluatorTests()
    {
        _mockLogger = new Mock<ILogger<QualityGateEvaluator>>();
        _evaluator = new QualityGateEvaluator(_mockLogger.Object);
    }

    [Fact]
    public void Evaluate_WithCriticalIssues_Fails()
    {
        // Arrange
        var reviewResult = new CodeReviewResult();
        reviewResult.Findings.Add(new ReviewFinding
        {
            RuleId = "ASYNC002",
            Message = "Sync-over-async detected",
            Severity = ReviewSeverity.Critical,
            Category = IssueCategory.AsyncMisuse
        });

        // Act
        var result = _evaluator.Evaluate(reviewResult);

        // Assert
        Assert.False(result.Passed);
        Assert.Single(result.Violations);
        Assert.Equal("NoCriticalIssues", result.Violations.First().RuleName);
    }

    [Fact]
    public void Evaluate_WithTooManyWarnings_Fails()
    {
        // Arrange
        var reviewResult = new CodeReviewResult();
        for (int i = 0; i < 10; i++)
        {
            reviewResult.Findings.Add(new ReviewFinding
            {
                Message = $"Warning {i}",
                Severity = ReviewSeverity.Warning,
                Category = IssueCategory.CodeSmell
            });
        }

        // Act
        var result = _evaluator.Evaluate(reviewResult);

        // Assert
        Assert.False(result.Passed);
        var warningViolation = result.Violations.FirstOrDefault(v => v.RuleName == "MaxWarnings");
        Assert.NotNull(warningViolation);
    }

    [Fact]
    public void Evaluate_WithSecurityIssues_Fails()
    {
        // Arrange
        var reviewResult = new CodeReviewResult();
        reviewResult.Findings.Add(new ReviewFinding
        {
            Message = "SQL injection risk",
            Severity = ReviewSeverity.Critical,
            Category = IssueCategory.SecurityIssue
        });

        // Act
        var result = _evaluator.Evaluate(reviewResult);

        // Assert
        Assert.False(result.Passed);
        Assert.Contains(result.Violations, v => v.RuleName == "NoSecurityIssues");
    }

    [Fact]
    public void Evaluate_WithNoIssues_Passes()
    {
        // Arrange
        var reviewResult = new CodeReviewResult();

        // Act
        var result = _evaluator.Evaluate(reviewResult);

        // Assert
        Assert.True(result.Passed);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Evaluate_WithOnlyInfoIssues_Passes()
    {
        // Arrange
        var reviewResult = new CodeReviewResult();
        for (int i = 0; i < 3; i++)
        {
            reviewResult.Findings.Add(new ReviewFinding
            {
                Message = $"Info {i}",
                Severity = ReviewSeverity.Info,
                Category = IssueCategory.CodeSmell
            });
        }

        // Act
        var result = _evaluator.Evaluate(reviewResult);

        // Assert
        Assert.True(result.Passed);
    }

    [Fact]
    public void GetRules_ReturnsAllRules()
    {
        // Act
        var rules = _evaluator.GetRules();

        // Assert
        Assert.NotEmpty(rules);
        Assert.Contains(rules, r => r.Name == "NoCriticalIssues");
        Assert.Contains(rules, r => r.Name == "MaxWarnings");
        Assert.Contains(rules, r => r.Name == "NoSecurityIssues");
    }
}

/// <summary>
/// Tests for AutoFixEngine.
/// </summary>
public class AutoFixEngineTests
{
    private Mock<ILogger<AutoFixEngine>> _mockLogger;
    private AutoFixEngine _engine;

    public AutoFixEngineTests()
    {
        _mockLogger = new Mock<ILogger<AutoFixEngine>>();
        _engine = new AutoFixEngine(_mockLogger.Object);
    }

    [Fact]
    public void CanAutoFix_WithNamingIssue_ReturnsTrue()
    {
        // Arrange
        var finding = new ReviewFinding
        {
            RuleId = "NAME001",
            CanAutoFix = true
        };

        // Act
        var canFix = _engine.CanAutoFix(finding);

        // Assert
        Assert.True(canFix);
    }

    [Fact]
    public void CanAutoFix_WithCriticalAsyncIssue_ReturnsFalse()
    {
        // Arrange
        var finding = new ReviewFinding
        {
            RuleId = "ASYNC002",
            CanAutoFix = false
        };

        // Act
        var canFix = _engine.CanAutoFix(finding);

        // Assert
        Assert.False(canFix);
    }

    [Fact]
    public void CanAutoFix_WithNotMarkedAutoFixable_ReturnsFalse()
    {
        // Arrange
        var finding = new ReviewFinding
        {
            RuleId = "NAME001",
            CanAutoFix = false
        };

        // Act
        var canFix = _engine.CanAutoFix(finding);

        // Assert
        Assert.False(canFix);
    }
}

/// <summary>
/// Integration tests for code review workflow.
/// </summary>
public class CodeReviewIntegrationTests
{
    private Mock<ILogger<ReviewAgent>> _mockReviewLogger;
    private Mock<ILogger<QualityGateEvaluator>> _mockGateLogger;
    private ReviewAgent _reviewAgent;
    private QualityGateEvaluator _gateEvaluator;

    public CodeReviewIntegrationTests()
    {
        _mockReviewLogger = new Mock<ILogger<ReviewAgent>>();
        _mockGateLogger = new Mock<ILogger<QualityGateEvaluator>>();
        _reviewAgent = new ReviewAgent(_mockReviewLogger.Object);
        _gateEvaluator = new QualityGateEvaluator(_mockGateLogger.Object);
    }

    [Fact]
    public void ReviewThenGate_WithGoodCode_Passes()
    {
        // Arrange
        var code = @"
public class GoodClass
{
    public async Task DoSomethingAsync()
    {
        await Task.Delay(100);
    }
}";

        // Act
        var findings = _reviewAgent.AnalyzeCode(code, "good.cs");
        var reviewResult = new CodeReviewResult
        {
            Findings = findings
        };
        var gateResult = _gateEvaluator.Evaluate(reviewResult);

        // Assert
        Assert.True(gateResult.Passed);
    }

    [Fact]
    public void ReviewThenGate_WithBadCode_Fails()
    {
        // Arrange
        var code = @"
public class BadClass
{
    public void DoWork()
    {
        var result = GetDataAsync().Result;
    }

    public async Task<string> GetDataAsync()
    {
        return await Task.FromResult(""data"");
    }
}";

        // Act
        var findings = _reviewAgent.AnalyzeCode(code, "bad.cs");
        var reviewResult = new CodeReviewResult
        {
            Findings = findings
        };
        var gateResult = _gateEvaluator.Evaluate(reviewResult);

        // Assert
        Assert.False(gateResult.Passed);
    }
}
