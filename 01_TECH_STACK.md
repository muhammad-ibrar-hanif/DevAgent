## DevAgent – Fixed Technology Stack

- Language: C#
- Framework: .NET 8 (LTS)
- IDE: Visual Studio
- Extension Model: VSIX
- AI Runtime: Local only (LM Studio)
- Primary LLM: Qwen2.5-Coder-14B
- Orchestration: Microsoft Semantic Kernel
- Agent Coordination: Microsoft Agent Framework
- MCP: ModelContextProtocol.Sdk
- Relational Storage: SQL Server Express
- Local State Storage: SQLite
- Vector Store: Build5Nines.SharpVector

Cloud services, SaaS APIs, or hosted AI models are NOT allowed.
## Local LLM Runtime (MANDATORY)

DevAgent uses a LOCAL LLM served by LM Studio.

- Base URL: http://localhost:1234/v1
- Models Endpoint: /models
- API Compatibility: OpenAI-compatible
- Authentication: NONE (no API key)
- Network: localhost only
- Internet access: NOT allowed

All LLM communication MUST use this endpoint.
Cloud-hosted LLMs are strictly forbidden.
