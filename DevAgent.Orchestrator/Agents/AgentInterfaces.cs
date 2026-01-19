namespace DevAgent.Orchestrator;

/// <summary>
/// Represents the input for an agent task (generic container for task parameters).
/// </summary>
public class AgentTaskInput
{
    /// <summary>Gets or sets the primary task description or query.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets optional parameters as a dictionary.</summary>
    public Dictionary<string, object> Parameters { get; set; } = new();
}

/// <summary>
/// Represents the output from an agent task (generic container for task results).
/// </summary>
public class AgentTaskOutput
{
    /// <summary>Gets or sets the result content or outcome.</summary>
    public string Result { get; set; } = string.Empty;

    /// <summary>Gets or sets additional metadata about the result.</summary>
    public Dictionary<string, object> Metadata { get; set; } = new();

    /// <summary>Gets or sets whether the task succeeded.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets any error message if the task failed.</summary>
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// Represents status updates during agent task execution.
/// </summary>
public class TaskStatusUpdate
{
    /// <summary>Gets or sets the current status.</summary>
    public AgentTaskStatus Status { get; set; }

    /// <summary>Gets or sets a human-readable progress message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets the progress percentage (0-100).</summary>
    public int ProgressPercentage { get; set; }

    /// <summary>Gets or sets any additional metadata.</summary>
    public Dictionary<string, object> Metadata { get; set; } = new();
}

/// <summary>
/// Base interface for all agent implementations.
/// Each agent handles a specific responsibility in the DevAgent orchestration system.
/// </summary>
public interface IAgent
{
    /// <summary>Gets the agent type identifier.</summary>
    AgentType AgentType { get; }

    /// <summary>Gets the agent's display name.</summary>
    string AgentName { get; }

    /// <summary>
    /// Executes a task assigned to this agent.
    /// </summary>
    /// <param name="taskId">The unique task identifier.</param>
    /// <param name="input">The task input.</param>
    /// <param name="cancellationToken">Cancellation token for interrupting execution.</param>
    /// <returns>The task output containing results or errors.</returns>
    Task<AgentTaskOutput> ExecuteAsync(string taskId, AgentTaskInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates whether the agent can process the given input.
    /// </summary>
    /// <param name="input">The task input to validate.</param>
    /// <returns>True if the input is valid for this agent; otherwise false.</returns>
    bool CanHandle(AgentTaskInput input);

    /// <summary>
    /// Gets the estimated execution time for the given input (for scheduling).
    /// </summary>
    /// <param name="input">The task input.</param>
    /// <returns>Estimated duration, or TimeSpan.Zero if unknown.</returns>
    TimeSpan EstimateExecutionTime(AgentTaskInput input);
}

/// <summary>
/// Requirement Agent: Analyzes requirements and creates requirement specifications.
/// Responsible for defining what the system should do.
/// </summary>
public interface IRequirementAgent : IAgent
{
    /// <summary>
    /// Analyzes raw user requirements and produces a structured requirement specification.
    /// </summary>
    /// <param name="rawRequirements">User-provided requirements text.</param>
    /// <param name="context">Optional context from memory.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured requirement specification JSON.</returns>
    Task<string> AnalyzeRequirementsAsync(string rawRequirements, string? context = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Domain Agent: Models domain knowledge and business logic.
/// Responsible for understanding the business context and constraints.
/// </summary>
public interface IDomainAgent : IAgent
{
    /// <summary>
    /// Analyzes requirements and extracts domain models, entities, and relationships.
    /// </summary>
    /// <param name="requirements">The requirement specification.</param>
    /// <param name="existingDomain">Optional existing domain model JSON.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Domain model specification (entities, relationships, constraints).</returns>
    Task<string> ModelDomainAsync(string requirements, string? existingDomain = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Code Agent: Generates and refactors code.
/// Responsible for implementing the designed solution.
/// </summary>
public interface ICodeAgent : IAgent
{
    /// <summary>
    /// Generates code based on requirements and domain model.
    /// </summary>
    /// <param name="requirements">The requirement specification.</param>
    /// <param name="domainModel">The domain model specification.</param>
    /// <param name="language">Target programming language (e.g., "C#", "Python").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Generated source code.</returns>
    Task<string> GenerateCodeAsync(string requirements, string domainModel, string language = "C#", CancellationToken cancellationToken = default);

    /// <summary>
    /// Refactors existing code for improvements (readability, performance, etc.).
    /// </summary>
    /// <param name="sourceCode">The code to refactor.</param>
    /// <param name="refactoringGoal">Goal of refactoring (e.g., "improve performance", "add error handling").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Refactored source code with explanations.</returns>
    Task<string> RefactorCodeAsync(string sourceCode, string refactoringGoal, CancellationToken cancellationToken = default);
}

/// <summary>
/// Test Agent: Creates unit and integration tests.
/// Responsible for ensuring code quality and coverage.
/// </summary>
public interface ITestAgent : IAgent
{
    /// <summary>
    /// Generates unit tests for the given source code.
    /// </summary>
    /// <param name="sourceCode">The code to test.</param>
    /// <param name="testFramework">Test framework to use (e.g., "xunit", "nunit", "mstest").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Generated test code.</returns>
    Task<string> GenerateUnitTestsAsync(string sourceCode, string testFramework = "xunit", CancellationToken cancellationToken = default);

    /// <summary>
    /// Generates integration tests for system interactions.
    /// </summary>
    /// <param name="sourceCode">The code to test.</param>
    /// <param name="integrationScenarios">Described scenarios to test.</param>
    /// <param name="testFramework">Test framework to use.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Generated integration test code.</returns>
    Task<string> GenerateIntegrationTestsAsync(string sourceCode, string integrationScenarios, string testFramework = "xunit", CancellationToken cancellationToken = default);
}

/// <summary>
/// Debug Agent: Debugs issues and diagnoses problems.
/// Responsible for identifying and fixing bugs.
/// </summary>
public interface IDebugAgent : IAgent
{
    /// <summary>
    /// Analyzes error information and proposes fixes.
    /// </summary>
    /// <param name="errorMessage">The error or exception message.</param>
    /// <param name="stackTrace">The stack trace of the error.</param>
    /// <param name="sourceCode">Optional source code context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Diagnosis and proposed fix.</returns>
    Task<string> DiagnoseAsync(string errorMessage, string stackTrace, string? sourceCode = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs root cause analysis for a failing test or system behavior.
    /// </summary>
    /// <param name="failureDescription">Description of what is failing.</param>
    /// <param name="logs">Relevant logs or output.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Root cause analysis and remediation steps.</returns>
    Task<string> AnalyzeFailureAsync(string failureDescription, string logs, CancellationToken cancellationToken = default);
}

/// <summary>
/// Review Agent: Reviews code quality and best practices.
/// Responsible for ensuring adherence to standards and best practices.
/// </summary>
public interface IReviewAgent : IAgent
{
    /// <summary>
    /// Reviews code for quality, standards adherence, and best practices.
    /// </summary>
    /// <param name="sourceCode">The code to review.</param>
    /// <param name="standards">Code standards to check against (e.g., style guide URL or rules).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Review findings with recommendations.</returns>
    Task<string> ReviewCodeAsync(string sourceCode, string? standards = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reviews a requirements specification for completeness and ambiguities.
    /// </summary>
    /// <param name="requirements">The requirement specification to review.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Review findings with clarification requests.</returns>
    Task<string> ReviewRequirementsAsync(string requirements, CancellationToken cancellationToken = default);
}

/// <summary>
/// DevOps Agent: Handles CI/CD, deployment, and DevOps tasks.
/// Responsible for build, test, and deployment orchestration.
/// </summary>
public interface IDevOpsAgent : IAgent
{
    /// <summary>
    /// Triggers a build for the given source code or project.
    /// </summary>
    /// <param name="projectPath">Path to the project or solution file.</param>
    /// <param name="buildConfiguration">Build configuration (e.g., "Debug", "Release").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Build result with status and any errors.</returns>
    Task<string> BuildAsync(string projectPath, string buildConfiguration = "Debug", CancellationToken cancellationToken = default);

    /// <summary>
    /// Deploys artifacts to a target environment.
    /// </summary>
    /// <param name="artifactPath">Path to the artifact to deploy.</param>
    /// <param name="targetEnvironment">Target environment (e.g., "staging", "production").</param>
    /// <param name="deploymentConfig">Optional deployment configuration JSON.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Deployment result with status.</returns>
    Task<string> DeployAsync(string artifactPath, string targetEnvironment, string? deploymentConfig = null, CancellationToken cancellationToken = default);
}
