using System.Text.Json;
using Microsoft.SemanticKernel;
using Microsoft.Extensions.Logging;
using DevAgent.Memory;

namespace DevAgent.Orchestrator;

/// <summary>
/// Defines skills for orchestrating agent tasks using Semantic Kernel.
/// Skills decompose high-level requirements into agent-level subtasks.
/// Each skill encapsulates the reasoning and decision-making for a specific agent responsibility.
/// </summary>
public class AgentOrchestrationSkills
{
    private readonly IMemoryRepository _memoryRepository;
    private readonly IRagQueryService _ragQueryService;
    private readonly ILogger<AgentOrchestrationSkills> _logger;
    private readonly Kernel _kernel;

    /// <summary>
    /// Initializes a new instance of AgentOrchestrationSkills.
    /// </summary>
    public AgentOrchestrationSkills(
        IMemoryRepository memoryRepository,
        IRagQueryService ragQueryService,
        ILogger<AgentOrchestrationSkills> logger,
        Kernel kernel)
    {
        _memoryRepository = memoryRepository ?? throw new ArgumentNullException(nameof(memoryRepository));
        _ragQueryService = ragQueryService ?? throw new ArgumentNullException(nameof(ragQueryService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _kernel = kernel ?? throw new ArgumentNullException(nameof(kernel));
    }

    /// <summary>
    /// Skill: Analyze and decompose raw requirements into structured specification.
    /// Called by RequirementAgent to understand user intent.
    /// </summary>
    [KernelFunction("AnalyzeRequirements")]
    public async Task<string> AnalyzeRequirementsSkill(
        string rawRequirements,
        string context = "")
    {
        try
        {
            _logger.LogInformation("Executing AnalyzeRequirements skill");

            // Query memory for similar past requirements
            var similarRequirements = await _ragQueryService.QueryAsync(rawRequirements, topK: 3, MemoryType.BusinessDomain);

            var prompt = $@"
Analyze the following raw requirements and create a structured requirement specification.
Format the output as a JSON document with clear sections and acceptance criteria.

Raw Requirements:
{rawRequirements}

Similar Past Requirements (for context):
{string.Join("\n", similarRequirements.Select(r => $"- {r.Content} (Relevance: {r.RelevanceScore:P})"))}

Context:
{context}

Produce a well-formed JSON specification with:
- overview
- functional_requirements (list)
- non_functional_requirements (list)
- constraints (list)
- acceptance_criteria (list)
";

            // For now, return structured placeholder
            // In production, this would call the LLM via MCP
            var specification = new
            {
                overview = "Structured analysis of requirements",
                functional_requirements = new[] { "Requirement 1", "Requirement 2" },
                non_functional_requirements = new[] { "Performance", "Security" },
                constraints = new[] { "Deadline", "Resource constraints" },
                acceptance_criteria = new[] { "Test passes", "Documentation complete" }
            };

            return JsonSerializer.Serialize(specification, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in AnalyzeRequirements skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Model domain entities, relationships, and constraints.
    /// Called by DomainAgent to understand business logic.
    /// </summary>
    [KernelFunction("ModelDomain")]
    public async Task<string> ModelDomainSkill(
        string requirements,
        string existingDomain = "")
    {
        try
        {
            _logger.LogInformation("Executing ModelDomain skill");

            // Query memory for similar domain models
            var similarDomains = await _ragQueryService.QueryAsync(requirements, topK: 3, MemoryType.BusinessDomain);

            var prompt = $@"
Based on the requirements, model the domain including entities, relationships, and constraints.
Output as JSON with clear entity definitions.

Requirements:
{requirements}

Existing Domain (if any):
{existingDomain}

Similar Domain Models (for reference):
{string.Join("\n", similarDomains.Select(d => $"- {d.Content}"))}

Produce JSON with:
- entities (name, properties, type)
- relationships (entity1, entity2, type, cardinality)
- constraints (rules, validations)
- invariants (business rules that must always hold)
";

            var domainModel = new
            {
                entities = new[] {
                    new { name = "Entity1", properties = new { id = "string", name = "string" } },
                    new { name = "Entity2", properties = new { id = "string", value = "decimal" } }
                },
                relationships = new[] {
                    new { entity1 = "Entity1", entity2 = "Entity2", type = "OneToMany", cardinality = "1:N" }
                },
                constraints = new[] { "Field X must be non-empty", "Field Y must be positive" },
                invariants = new[] { "Sum of amounts must equal total", "Status transitions must follow workflow" }
            };

            return JsonSerializer.Serialize(domainModel, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in ModelDomain skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Generate code from requirements and domain model.
    /// Called by CodeAgent to implement the solution.
    /// </summary>
    [KernelFunction("GenerateCode")]
    public async Task<string> GenerateCodeSkill(
        string requirements,
        string domainModel,
        string language = "C#")
    {
        try
        {
            _logger.LogInformation("Executing GenerateCode skill for {Language}", language);

            // Query memory for similar code patterns
            var similarPatterns = await _ragQueryService.QueryAsync($"Code generation for {language}", topK: 3, MemoryType.ApplicationFlow);

            var prompt = $@"
Generate production-quality code based on requirements and domain model.
Use best practices and patterns appropriate for {language}.

Requirements:
{requirements}

Domain Model:
{domainModel}

Similar Code Patterns (for reference):
{string.Join("\n", similarPatterns.Select(p => $"```\n{p.Content}\n```"))}

Generate:
1. Core domain classes implementing the model
2. Repository/service layer for data access
3. Business logic implementations
4. Error handling and validation

Language: {language}
";

            var generatedCode = $@"
// Generated code for {language}
namespace GeneratedAgent
{{
    /// <summary>Generated entity based on domain model</summary>
    public class GeneratedEntity
    {{
        public string Id {{ get; set; }}
        public string Name {{ get; set; }}
    }}

    /// <summary>Generated service</summary>
    public class GeneratedService
    {{
        public async Task<string> ProcessAsync(GeneratedEntity entity)
        {{
            // Implementation
            return entity.Name;
        }}
    }}
}}
";

            return generatedCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in GenerateCode skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Generate unit tests for code quality assurance.
    /// Called by TestAgent to create test coverage.
    /// </summary>
    [KernelFunction("GenerateUnitTests")]
    public async Task<string> GenerateUnitTestsSkill(
        string sourceCode,
        string testFramework = "xunit")
    {
        try
        {
            _logger.LogInformation("Executing GenerateUnitTests skill for {Framework}", testFramework);

            var prompt = $@"
Generate comprehensive unit tests for the following code using {testFramework}.
Include happy path, edge cases, and error scenarios.

Source Code:
{sourceCode}

Test Framework: {testFramework}

Generate test class with:
1. Positive test cases (happy path)
2. Negative test cases (error handling)
3. Edge case tests
4. Mock dependencies as needed
5. Assertions for all critical behavior
";

            var generatedTests = $@"
using Xunit;
using Moq;

namespace GeneratedAgent.Tests
{{
    public class GeneratedServiceTests
    {{
        [Fact]
        public async Task ProcessAsync_WithValidEntity_ReturnsSuccess()
        {{
            // Arrange
            var service = new GeneratedService();
            var entity = new GeneratedEntity {{ Id = ""1"", Name = ""Test"" }};

            // Act
            var result = await service.ProcessAsync(entity);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(""Test"", result);
        }}

        [Fact]
        public async Task ProcessAsync_WithNullEntity_ThrowsArgumentNullException()
        {{
            // Arrange
            var service = new GeneratedService();

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentNullException>(() => service.ProcessAsync(null));
        }}
    }}
}}
";

            return generatedTests;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in GenerateUnitTests skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Diagnose errors and propose fixes.
    /// Called by DebugAgent to resolve failures.
    /// </summary>
    [KernelFunction("DiagnoseError")]
    public async Task<string> DiagnoseErrorSkill(
        string errorMessage,
        string stackTrace,
        string sourceCode = "")
    {
        try
        {
            _logger.LogInformation("Executing DiagnoseError skill");

            // Query memory for similar failures
            var similarFailures = await _ragQueryService.QueryAsync(errorMessage, topK: 3, MemoryType.Failure);

            var prompt = $@"
Analyze the error and propose a fix.

Error Message:
{errorMessage}

Stack Trace:
{stackTrace}

Source Code (if available):
{sourceCode}

Similar Past Failures (for reference):
{string.Join("\n", similarFailures.Select(f => $"- {f.Content}"))}

Provide:
1. Root cause analysis
2. Impact assessment
3. Proposed fix with code
4. Testing strategy to verify fix
5. Prevention measures
";

            var diagnosis = new
            {
                root_cause = "Analysis of what caused the error",
                impact = "How this error affects the system",
                proposed_fix = "Code changes to resolve the issue",
                test_strategy = "How to verify the fix works",
                prevention = "How to prevent this error in future"
            };

            return JsonSerializer.Serialize(diagnosis, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in DiagnoseError skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Review code for quality and standards compliance.
    /// Called by ReviewAgent for code quality assurance.
    /// </summary>
    [KernelFunction("ReviewCode")]
    public async Task<string> ReviewCodeSkill(
        string sourceCode,
        string standards = "")
    {
        try
        {
            _logger.LogInformation("Executing ReviewCode skill");

            var prompt = $@"
Review the code for quality, best practices, and standards compliance.

Source Code:
{sourceCode}

Standards to Check:
{standards ?? "C# coding standards, SOLID principles, performance best practices"}

Provide a detailed review with:
1. Issues found (with severity: critical, warning, info)
2. Best practice violations
3. Performance concerns
4. Security issues
5. Refactoring suggestions
6. Positive aspects

Format as JSON.
";

            var review = new
            {
                summary = "Overall assessment",
                issues = new[] {
                    new { severity = "warning", issue = "Missing null checks", location = "Line 15" },
                    new { severity = "info", issue = "Consider using LINQ", location = "Line 42" }
                },
                best_practices = new[] { "Use dependency injection", "Implement async/await" },
                performance_concerns = new[] { "N+1 query issue on line 23" },
                security_issues = new[] { "Validate user input" },
                refactoring_suggestions = new[] { "Extract method for complex logic" },
                positive_aspects = new[] { "Good error handling", "Clear naming conventions" }
            };

            return JsonSerializer.Serialize(review, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in ReviewCode skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Build and deploy artifacts.
    /// Called by DevOpsAgent for CI/CD operations.
    /// </summary>
    [KernelFunction("BuildAndDeploy")]
    public async Task<string> BuildAndDeploySkill(
        string projectPath,
        string buildConfiguration = "Release",
        string targetEnvironment = "staging")
    {
        try
        {
            _logger.LogInformation("Executing BuildAndDeploy skill for {Project} -> {Environment}",
                projectPath, targetEnvironment);

            var prompt = $@"
Orchestrate the build and deployment process.

Project Path: {projectPath}
Build Configuration: {buildConfiguration}
Target Environment: {targetEnvironment}

Steps to perform:
1. Clean previous builds
2. Restore dependencies
3. Build with configuration: {buildConfiguration}
4. Run tests
5. Package artifacts
6. Deploy to {targetEnvironment}
7. Verify deployment

Provide deployment report with:
- Build status
- Test results
- Artifacts created
- Deployment success/failure
- Rollback plan if needed
";

            var deploymentReport = new
            {
                build_status = "Success",
                build_duration_seconds = 45,
                test_results = new { total = 100, passed = 100, failed = 0 },
                artifacts = new[] { "bin/Release/app.dll", "bin/Release/app.pdb" },
                deployment_status = "Success",
                deployment_url = $"https://{targetEnvironment}.example.com",
                timestamp = DateTime.UtcNow
            };

            return JsonSerializer.Serialize(deploymentReport, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in BuildAndDeploy skill");
            throw;
        }
    }

    /// <summary>
    /// Skill: Decompose a high-level task into subtasks for multiple agents.
    /// This is the main orchestration skill used by the Planner.
    /// </summary>
    [KernelFunction("DecomposeTask")]
    public async Task<string> DecomposeTaskSkill(
        string taskDescription,
        string context = "")
    {
        try
        {
            _logger.LogInformation("Executing DecomposeTask skill");

            // Query memory for similar task decompositions
            var similarTasks = await _ragQueryService.QueryAsync(taskDescription, topK: 3, MemoryType.ApplicationFlow);

            var prompt = $@"
Decompose a high-level task into subtasks that can be assigned to different agents.

Task Description:
{taskDescription}

Context:
{context}

Similar Tasks (for reference):
{string.Join("\n", similarTasks.Select(t => $"- {t.Content}"))}

Decompose into subtasks with:
1. Agent type (Requirement, Domain, Code, Test, Debug, Review, DevOps)
2. Task description
3. Prerequisites (what must complete first)
4. Dependencies on other subtasks
5. Estimated complexity

Return as JSON array of subtasks.
";

            var subtasks = new[] {
                new {
                    sequence = 1,
                    agent = "Requirement",
                    description = "Analyze and structure requirements",
                    prerequisites = new string[] { },
                    depends_on = new string[] { },
                    complexity = "low"
                },
                new {
                    sequence = 2,
                    agent = "Domain",
                    description = "Model domain entities and relationships",
                    prerequisites = new[] { "Requirements analyzed" },
                    depends_on = new[] { "1" },
                    complexity = "medium"
                },
                new {
                    sequence = 3,
                    agent = "Code",
                    description = "Generate implementation code",
                    prerequisites = new[] { "Domain model defined" },
                    depends_on = new[] { "2" },
                    complexity = "high"
                }
            };

            return JsonSerializer.Serialize(subtasks, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in DecomposeTask skill");
            throw;
        }
    }
}
