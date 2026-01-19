namespace DevAgent.Persistence
{
    public interface IAgentStateRepository
    {
        Task SaveAsync(object state); // Use object for now
        Task<object> GetByTaskIdAsync(string taskId);
    }
}
