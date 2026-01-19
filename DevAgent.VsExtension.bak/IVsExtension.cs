namespace DevAgent.VsExtension;

/// <summary>
/// Visual Studio extension interface.
/// Integrates DevAgent into Visual Studio IDE.
/// </summary>
public interface IVsExtension
{
    Task InitializeAsync();
    Task<string> GetExtensionVersionAsync();
}
