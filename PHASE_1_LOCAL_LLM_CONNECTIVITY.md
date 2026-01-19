# PHASE 1 – Local LLM Connectivity

## Overview

PHASE 1 implements direct connectivity to **LM Studio** (local OpenAI-compatible API) for model discovery and chat completions. No cloud services or API keys are used.

## Architecture

### Components

#### **DevAgent.Shared/Llm**
- **ILlmClient** – Interface for LM Studio connectivity
- **LlmClient** – HTTP client implementation using OpenAI-compatible API
- **HealthCheckResult** – DTO for health check response with model list

#### **LM Studio Endpoints Used**
```
GET  http://localhost:1234/v1/models               # List available models
POST http://localhost:1234/v1/chat/completions     # Send chat message
```

All communication is local (no cloud dependencies).

### Design Principles

1. **Local-Only**: Hardcoded to `http://localhost:1234/v1` (configurable via `LlmOptions`)
2. **OpenAI-Compatible**: Uses standard OpenAI API format for maximum compatibility
3. **No Authentication**: Local endpoint requires no API key
4. **Timeout Protection**: 10-second timeout to fail fast if LM Studio is unavailable
5. **Error Handling**: Graceful degradation with detailed error messages

## Implementation Details

### LlmClient Features

#### 1. Health Check
```csharp
var result = await llmClient.HealthCheckAsync();
// Returns:
// - IsHealthy: bool (connectivity status)
// - AvailableModels: List<string> (model IDs)
// - ResponseTime: TimeSpan
// - ErrorMessage: string (if failed)
```

**Behavior:**
- Makes GET request to `/v1/models`
- Parses JSON response with model list
- Measures round-trip time
- Returns meaningful error messages for:
  - Network unreachable (`HttpRequestException`)
  - Timeout after 10 seconds (`TaskCanceledException`)
  - Invalid HTTP status codes
  - Malformed JSON response

#### 2. Chat Message
```csharp
var response = await llmClient.SendChatMessageAsync(
    "You are a helpful coding assistant",
    "What is async/await in C#?"
);
```

**Implementation:**
- POST to `/v1/chat/completions`
- Uses OpenAI request format:
  ```json
  {
    "model": "qwen2.5-coder-14b",
    "messages": [
      { "role": "system", "content": "..." },
      { "role": "user", "content": "..." }
    ],
    "temperature": 0.7,
    "max_tokens": 500
  }
  ```
- Returns the assistant's response text
- Throws `InvalidOperationException` on failure

### OpenAI-Compatible JSON Format

All JSON schemas match OpenAI's API structure:

```csharp
// Models response
{
  "data": [
    { "id": "qwen2.5-coder-14b", "object": "model" },
    { "id": "mistral-7b", "object": "model" }
  ]
}

// Chat completion request
{
  "model": "qwen2.5-coder-14b",
  "messages": [
    { "role": "system", "content": "..." },
    { "role": "user", "content": "..." }
  ],
  "temperature": 0.7,
  "max_tokens": 500
}

// Chat completion response
{
  "choices": [
    {
      "message": {
        "role": "assistant",
        "content": "The response text..."
      }
    }
  ]
}
```

## Configuration

### LlmOptions (DevAgent.Shared/Configuration/LlmOptions.cs)

```csharp
public sealed class LlmOptions
{
    public string BaseUrl { get; init; } = "http://localhost:1234/v1";
    public string ChatModel { get; init; } = "qwen2.5-coder-14b";
    public string EmbeddingModel { get; init; } = "text-embedding";
}
```

**Requirements:**
- LM Studio must be running on `http://localhost:1234`
- Default model: **Qwen2.5-Coder-14B**
- All settings configurable at startup

## Dependency Injection

Registration in `Program.cs`:

```csharp
// Register configuration
var llmOptions = new LlmOptions();
services.AddSingleton(llmOptions);

// Register LLM Client
services.AddSingleton<ILlmClient>(new LlmClient(llmOptions));

// Use in code
var llmClient = serviceProvider.GetRequiredService<ILlmClient>();
var healthCheck = await llmClient.HealthCheckAsync();
```

## Usage Example

```csharp
var llmClient = provider.GetRequiredService<ILlmClient>();

// 1. Check connectivity and list models
var health = await llmClient.HealthCheckAsync();
if (health.IsHealthy)
{
    Console.WriteLine($"Connected! Models: {string.Join(", ", health.AvailableModels)}");
}
else
{
    Console.WriteLine($"Error: {health.ErrorMessage}");
}

// 2. Send a chat message
var response = await llmClient.SendChatMessageAsync(
    systemPrompt: "You are a helpful assistant.",
    userMessage: "Explain async/await"
);
Console.WriteLine(response);
```

## Testing

### Unit Tests (DevAgent.Tests.Shared/LlmClientTests.cs)

Tests cover:
1. **Constructor validation** – Null options throw `ArgumentNullException`
2. **Health check with unavailable endpoint** – Returns failed status with error message
3. **Response time measurement** – Verifies timing is always captured
4. **Base URL retrieval** – Confirms configuration is accessible

**Running tests:**
```bash
dotnet test DevAgent.Tests.Shared/DevAgent.Tests.Shared.csproj
```

### Integration Testing with LM Studio

To test with a live LM Studio instance:

1. **Start LM Studio:**
   ```bash
   # LM Studio runs on http://localhost:1234 by default
   ```

2. **Load Qwen2.5-Coder-14B model** in LM Studio

3. **Run CLI to see health check output:**
   ```bash
   dotnet run --project DevAgent.CLI
   ```

**Expected output:**
```
=== PHASE 1: Local LLM Connectivity Health Check ===

Base URL: http://localhost:1234/v1
Status: ✓ Connected
Response Time: 45.32ms
Available Models (1):
  • qwen2.5-coder-14b

=== DevAgent Orchestrator Initialized ===
```

## Error Scenarios

### LM Studio Not Running
```
Status: ✗ Failed
Error: Cannot reach LM Studio: No connection could be made because the target machine actively refused it.
```

### Timeout (LM Studio Slow)
```
Status: ✗ Failed
Error: LM Studio request timed out after 10.0s: The operation was canceled.
```

### Invalid Response
```
Status: ✗ Failed
Error: Invalid models response format
```

## Constraints & Assumptions

✓ **Local-only** – No cloud AI services  
✓ **OpenAI-compatible** – Works with any OpenAI API clone  
✓ **No authentication** – Local endpoint  
✓ **Configurable** – Base URL changeable via `LlmOptions`  
✓ **Timeout protection** – 10-second limit prevents hangs  
✓ **Error resilient** – Graceful failure with detailed messages  

## Next Phase (PHASE 2)

- Integrate memory system to persist health check results
- Add memory recording for LLM interactions
- Implement embedding generation for semantic search
- Add logging via Microsoft.Extensions.Logging

---

**PHASE 1 Status: ✅ COMPLETE**
