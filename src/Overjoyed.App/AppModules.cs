using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.App;

/// <summary>The modules the app knows about. Adding a module = adding it here.</summary>
internal static class AppModules
{
    /// <summary>
    /// The input modules: the dial the overlay draws (passed in, so there's one), plus new instances of the others.
    /// Not started: the engine starts them. The layout editor only reads their Triggers.
    /// </summary>
    public static IInputModule[] CreateInputs(DialInput dial) => new IInputModule[] { dial, new GamepadInput() };

    /// <summary>New, not yet started instances: each user (the engine, the output tester) starts and stops its own.</summary>
    public static IOutputModule[] CreateOutputs() => new IOutputModule[] { new KeyboardOutput(), new MouseOutput(), new XboxOutput() };
}
