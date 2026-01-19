Rules:
- Work on ONE phase at a time
- Explain intent before writing code
- Never skip phases
- Never invent features
- Stop and ask if instructions conflict

IMPORTANT:
All LLM calls in DevAgent MUST target the local LM Studio endpoint:
http://localhost:1234/v1

If any generated code references:
- api.openai.com
- Azure OpenAI
- Environment-based API keys

STOP and correct the implementation.