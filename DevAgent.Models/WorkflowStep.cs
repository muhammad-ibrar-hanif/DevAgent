namespace DevAgent.Models
{
    public enum WorkflowStep
    {
        None = 0,
        ReceiveUserStory,
        ParseUserStory,
        RetrieveContext,
        GenerateCode,
        GenerateTests,
        WriteFiles,
        BuildSolution,
        DetectCompileErrors,
        FixCompileErrors,
        RunTests,
        DetectRuntimeErrors,
        FixRuntimeErrors,
        CodeReview,
        CreatePullRequest,
        ProvideFeedback,
        Completed
    }
}
