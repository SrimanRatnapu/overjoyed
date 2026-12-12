namespace Overjoyed.Modules.Windows.Tests;

/// <summary>
/// A test that needs Windows, e.g. because it loads the ViGEm library. Shows as skipped on Mac and Linux
/// instead of failing.
/// </summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
            Skip = "Needs Windows (loads the ViGEm library).";
    }
}
