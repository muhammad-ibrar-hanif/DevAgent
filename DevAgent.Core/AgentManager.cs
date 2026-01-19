using DevAgent.Persistence;

public class AgentManager
{
    private readonly IAgentStateRepository _repo;

    public AgentManager(IAgentStateRepository repo)
    {
        _repo = repo;
    }

    public async Task ResumeTask(string taskId)
    {
        var state = await _repo.GetByTaskIdAsync(taskId);
        // cast and continue workflow
    }
}
