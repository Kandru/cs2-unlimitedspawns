using Microsoft.Extensions.Logging;

namespace UnlimitedSpawns
{
    public partial class UnlimitedSpawns
    {
        private bool DebugEnabled => Config is { Debug: true };

        private void LogInfo(string message, params object?[] args) =>
            Logger?.LogInformation(message, args);

        private void LogDebug(string message, params object?[] args)
        {
            if (DebugEnabled)
            {
                Logger?.LogDebug(message, args);
            }
        }

        private void LogWarning(string message, params object?[] args) =>
            Logger?.LogWarning(message, args);

        private void LogWarning(Exception exception, string message) =>
            Logger?.LogWarning(exception, message);

        private void LogError(Exception exception, string message) =>
            Logger?.LogError(exception, message);
    }
}
