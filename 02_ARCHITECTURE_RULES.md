DevAgent Architecture Rules:

- DevAgent is a multi-agent system, not a single agent
- Each project has a single responsibility
- DevAgent.Orchestrator coordinates but does not implement logic
- DevAgent.Memory is the only project allowed to persist memory
- DevAgent.Mcp is the only project allowed to select models or tools
- Cross-project access must go through interfaces in DevAgent.Shared

## LLM Integration Rules

- DevAgent must treat LM Studio as an OpenAI-compatible API
- Do NOT use Azure OpenAI
- Do NOT use OpenAI cloud endpoints
- Base address MUST be configurable
- Default base address is http://localhost:1234/v1