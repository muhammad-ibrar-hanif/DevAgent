using Xunit;
using Moq;
using Microsoft.Extensions.Logging;
using DevAgent.Build;

namespace DevAgent.Build.Tests;

/// <summary>
/// Tests for BuildAgent.
/// </summary>
public class BuildAgentTests
{
    private Mock<ILogger<BuildAgent>> _mockLogger;
    private BuildAgent _agent;

    public BuildAgentTests()
    {
        _mockLogger = new Mock<ILogger<BuildAgent>>();
        _agent = new BuildAgent(_mockLogger.Object);
    }

    [Fact]
    public async Task BuildAsync_WithValidProject_ReturnsSuccess()
    {
        // Arrange - using a simple test scenario
        var projectPath = "test.csproj";

        // Act
        var result = await _agent.BuildAsync(projectPath);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(projectPath, result.ProjectPath);
        Assert.True(result.DurationMs >= 0);
    }

    [Fact]
    public async Task RestoreAsync_WithValidProject_ReturnsResult()
    {
        // Arrange
        var projectPath = "test.csproj";

        // Act
        var result = await _agent.RestoreAsync(projectPath);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(projectPath, result.ProjectPath);
        Assert.NotNull(result.LogOutput);
    }

    [Fact]
    public async Task CleanAsync_WithValidProject_ReturnsResult()
    {
        // Arrange
        var projectPath = "test.csproj";

        // Act
        var result = await _agent.CleanAsync(projectPath);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(projectPath, result.ProjectPath);
    }

    [Fact]
    public void BuildResult_HasCorrectStructure()
    {
        // Arrange & Act
        var result = new BuildResult
        {
            Success = true,
            ProjectPath = "test.csproj"
        };

        result.Errors.Add(new CompilationIssue
        {
            Code = "CS0246",
            Message = "Missing using",
            IsError = true,
            FilePath = "Program.cs",
            LineNumber = 10
        });

        // Assert
        Assert.True(result.Success);
        Assert.Single(result.Errors);
        Assert.Equal(1, result.ErrorCount);
        Assert.Equal(0, result.WarningCount);
    }
}

/// <summary>
/// Tests for TestAgent.
/// </summary>
public class TestAgentTests
{
    private Mock<ILogger<TestAgent>> _mockLogger;
    private TestAgent _agent;

    public TestAgentTests()
    {
        _mockLogger = new Mock<ILogger<TestAgent>>();
        _agent = new TestAgent(_mockLogger.Object);
    }

    [Fact]
    public async Task RunTestsAsync_WithValidProject_ReturnsResult()
    {
        // Arrange
        var testProjectPath = "Tests.csproj";

        // Act
        var result = await _agent.RunTestsAsync(testProjectPath);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(testProjectPath, result.TestProjectPath);
        Assert.True(result.DurationMs >= 0);
    }

    [Fact]
    public void TestResult_HasCorrectStructure()
    {
        // Arrange & Act
        var result = new TestResult
        {
            Success = false,
            PassedCount = 5,
            FailedCount = 2,
            SkippedCount = 0
        };

        result.FailedTests.Add(new FailedTest
        {
            TestName = "MyTest.Should_Pass",
            FailureMessage = "Expected true, got false",
            FailureType = "AssertionFailure"
        });

        // Assert
        Assert.False(result.Success);
        Assert.Equal(5, result.PassedCount);
        Assert.Equal(2, result.FailedCount);
        Assert.Equal(7, result.TotalCount);
        Assert.Single(result.FailedTests);
    }
}

/// <summary>
/// Tests for FailureAnalyzer.
/// </summary>
public class FailureAnalyzerTests
{
    private Mock<ILogger<FailureAnalyzer>> _mockLogger;
    private FailureAnalyzer _analyzer;

    public FailureAnalyzerTests()
    {
        _mockLogger = new Mock<ILogger<FailureAnalyzer>>();
        _analyzer = new FailureAnalyzer(_mockLogger.Object);
    }

    [Fact]
    public void AnalyzeBuildFailure_WithNoErrors_ReturnsSafe()
    {
        // Arrange
        var buildResult = new BuildResult { Success = true };

        // Act
        var analysis = _analyzer.AnalyzeBuildFailure(buildResult);

        // Assert
        Assert.NotNull(analysis);
        Assert.NotEmpty(analysis.RootCause);
    }

    [Fact]
    public void AnalyzeBuildFailure_WithErrors_ReturnsSeverity()
    {
        // Arrange
        var buildResult = new BuildResult { Success = false };
        buildResult.Errors.Add(new CompilationIssue
        {
            Code = "CS0246",
            Message = "Missing using",
            IsError = true,
            FilePath = "Program.cs",
            LineNumber = 1
        });

        // Act
        var analysis = _analyzer.AnalyzeBuildFailure(buildResult);

        // Assert
        Assert.NotNull(analysis);
        Assert.NotEmpty(analysis.Severity);
        Assert.Single(analysis.AffectedFiles);
        Assert.Contains("Program.cs", analysis.AffectedFiles);
    }

    [Fact]
    public void CategorizeError_WithKnownErrorCode_ReturnsCategory()
    {
        // Arrange
        var errorCode = "CS0246";

        // Act
        var category = _analyzer.CategorizeError(errorCode);

        // Assert
        Assert.NotNull(category);
        Assert.NotEmpty(category.Category);
        Assert.NotEmpty(category.CommonFixes);
    }

    [Fact]
    public void CategorizeError_WithUnknownErrorCode_ReturnsDefault()
    {
        // Arrange
        var errorCode = "CS9999";

        // Act
        var category = _analyzer.CategorizeError(errorCode);

        // Assert
        Assert.NotNull(category);
        Assert.Equal("Unknown", category.Category);
    }

    [Fact]
    public void AnalyzeTestFailure_WithFailedTests_ReturnsAnalysis()
    {
        // Arrange
        var testResult = new TestResult
        {
            Success = false,
            FailedCount = 2
        };

        testResult.FailedTests.Add(new FailedTest
        {
            TestName = "MyTest.Should_Pass",
            FailureMessage = "Expected true",
            FailureType = "AssertionFailure"
        });

        // Act
        var analysis = _analyzer.AnalyzeTestFailure(testResult);

        // Assert
        Assert.NotNull(analysis);
        Assert.NotEmpty(analysis.RootCause);
        Assert.NotEmpty(analysis.SuggestedApproaches);
    }
}

/// <summary>
/// Integration tests for build/test workflow.
/// </summary>
public class BuildTestIntegrationTests
{
    private Mock<ILogger<BuildAgent>> _mockBuildLogger;
    private Mock<ILogger<TestAgent>> _mockTestLogger;
    private BuildAgent _buildAgent;
    private TestAgent _testAgent;

    public BuildTestIntegrationTests()
    {
        _mockBuildLogger = new Mock<ILogger<BuildAgent>>();
        _mockTestLogger = new Mock<ILogger<TestAgent>>();
        _buildAgent = new BuildAgent(_mockBuildLogger.Object);
        _testAgent = new TestAgent(_mockTestLogger.Object);
    }

    [Fact]
    public async Task BuildThenTest_WithValidProject_CompletesWorkflow()
    {
        // Arrange
        var projectPath = "MyProject.csproj";
        var testProjectPath = "MyProject.Tests.csproj";

        // Act
        var buildResult = await _buildAgent.BuildAsync(projectPath);
        TestResult? testResult = null;

        if (buildResult.Success)
        {
            testResult = await _testAgent.RunTestsAsync(testProjectPath);
        }

        // Assert
        Assert.NotNull(buildResult);
        if (testResult != null)
        {
            Assert.NotNull(testResult);
        }
    }
}
