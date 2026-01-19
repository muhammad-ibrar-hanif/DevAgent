using DevAgent.Models;
using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;

namespace DevAgent.Persistence
{
    public class AgentStateRepository
    {
        private readonly DevAgentDbContext _db;

        public AgentStateRepository(DevAgentDbContext db)
        {
            _db = db;
        }

        public async Task<AgentState?> GetByTaskIdAsync(string taskId)
        {
            return await _db.AgentStates
                .FirstOrDefaultAsync(a => a.TaskId == taskId); // concrete type
        }

        public async Task SaveAsync(AgentState state)
        {
            var existing = await _db.AgentStates
                .FirstOrDefaultAsync(a => a.TaskId == state.TaskId);

            if (existing == null)
            {
                _db.AgentStates.Add(state);
            }
            else
            {
                existing.CurrentStep = state.CurrentStep;
                existing.LastUpdated = System.DateTime.UtcNow;
                existing.Notes = state.Notes;
            }

            await _db.SaveChangesAsync();
        }
    }
}
