using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

/// <summary>The output modules the app knows about. Adding an output = adding it here.</summary>
internal static class AppModules
{
    /// <summary>New, not yet started instances: each user (the engine, the output tester) starts and stops its own.</summary>
    public static IOutputModule[] CreateOutputs() => new IOutputModule[] { new KeyboardOutput(), new MouseOutput(), new XboxOutput() };
}
