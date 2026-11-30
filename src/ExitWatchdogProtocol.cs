namespace FocusMode;

internal static class ExitWatchdogProtocol
{
    public const string MainExecutable = "FocusMode.exe";
    public const string WatchdogExecutable = "FocusMode.Watchdog.exe";
    public const string RecoveryArgument = "--recover-exit";
    public const string SignalPrefix = @"Local\FocusMode.IntentionalExit.";
}
