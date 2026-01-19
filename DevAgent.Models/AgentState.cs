using System;

namespace DevAgent.Models
{
    public class AgentState
    {
        public int Id { get; set; } // PK for DB
        public string TaskId { get; set; } // Unique identifier for a feature/story
        public WorkflowStep CurrentStep { get; set; } = WorkflowStep.None;
        public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
        public string Notes { get; set; } = ""; // Optional short summary or LLM reasoning

        // Optional: pointer to last artifact, file, or error
        public int? LastArtifactId { get; set; }
        public int? LastErrorId { get; set; }
    }
}
