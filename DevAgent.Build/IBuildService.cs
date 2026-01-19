namespace DevAgent.Build;

/// <summary>
/// Build and test automation orchestration.
/// Handles CI/CD pipeline, test execution, and build validation.
/// </summary>
public interface IBuildService
{
    Task<bool> RunUnitTestsAsync();
    Task<bool> RunIntegrationTestsAsync();
    Task<bool> ValidateBuildAsync();
}
