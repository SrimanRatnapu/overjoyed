using Overjoyed.Core;
using Overjoyed.Modules.Windows;

namespace Overjoyed.Modules.Windows.Tests;

/// <summary>
/// Checks the layout files in the repo's layouts/ folder against the real modules: unknown triggers, outputs and
/// controls (a typo such as "LeftStick.Upp"), and presses bound to sticks or the other way round. Each of those
/// would silently do nothing in the app. Misspelled property names are caught by LayoutStore itself.
/// </summary>
public class BundledLayoutTests
{
    // The same modules the app uses (inputs in MainWindow.StartEngine(), outputs in AppModules.CreateOutputs()):
    // add new modules here too (see "Adding a module" in the README). None of them touches Windows until Start(), except that
    // XboxOutput can't even be created off Windows (it loads the ViGEm library), so it's stood in for by its names.
    private static readonly IInputModule[] Inputs = { new DialInput(), new GamepadInput() };
    private static readonly IOutputModule[] Outputs = { new KeyboardOutput(), new MouseOutput(), new NamesOnlyOutput("xbox", XboxControls.All, XboxControls.Sticks) };

    // Triggers that send Move signals. A Move can only drive a control the output lists in IHasMoveControls, and a
    // press can't drive those. Keep in step with GamepadInput.
    private static readonly HashSet<string> MoveTriggers = new(StringComparer.OrdinalIgnoreCase) { "gamepad.LeftStick", "gamepad.RightStick" };

    public static TheoryData<string> LayoutFiles()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.GetFiles(LayoutsFolder(), "*.json").Order(StringComparer.Ordinal))
            data.Add(Path.GetFileName(path));
        return data;
    }

    [Fact]
    public void There_are_bundled_layouts() => Assert.NotEmpty(LayoutFiles());

    [Theory]
    [MemberData(nameof(LayoutFiles))]
    public void Every_binding_uses_a_real_trigger_output_and_control(string fileName)
    {
        var layout = LayoutStore.Load(Path.Combine(LayoutsFolder(), fileName));
        var triggers = Inputs.SelectMany(i => i.Triggers).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();

        Assert.False(string.IsNullOrWhiteSpace(layout.Name), $"{fileName} has no name.");
        Assert.NotEmpty(layout.Bindings);

        for (int i = 0; i < layout.Bindings.Count; i++)
        {
            var b = layout.Bindings[i];
            var where = $"{fileName}, binding {i + 1}";

            if (!triggers.Contains(b.Trigger))
                problems.Add($"{where}: unknown trigger '{b.Trigger}'");

            var output = Outputs.FirstOrDefault(o => o.Id.Equals(b.Output, StringComparison.OrdinalIgnoreCase));
            if (output is null)
                problems.Add($"{where}: unknown output '{b.Output}'");
            else if (!output.Controls.Contains(b.Control, StringComparer.OrdinalIgnoreCase))
                problems.Add($"{where}: '{b.Output}' has no control '{b.Control}'");

            if (output is not null && triggers.Contains(b.Trigger)
                && MoveTriggers.Contains(b.Trigger) != OutputTester.IsMoveControl(output, b.Control))
            {
                problems.Add(MoveTriggers.Contains(b.Trigger)
                    ? $"{where}: stick '{b.Trigger}' can't drive '{b.Control}', which only reacts to presses"
                    : $"{where}: '{b.Trigger}' is a press, but '{b.Control}' only reacts to stick movement");
            }

            if (b.Scale <= 0)
                problems.Add($"{where}: scale must be above 0");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    // The csproj copies the repo's layouts/ next to the tests.
    private static string LayoutsFolder() => Path.Combine(AppContext.BaseDirectory, "layouts");

    /// <summary>An output that only has an id and control names: enough to check a layout's bindings.</summary>
    private sealed class NamesOnlyOutput(string id, IReadOnlyList<string> controls, IReadOnlyList<string> moveControls)
        : IOutputModule, IHasMoveControls
    {
        public string Id => id;
        public string DisplayName => id;
        public IReadOnlyList<string> Controls => controls;
        public IReadOnlyList<string> MoveControls => moveControls;
        public void Start() { }
        public void Stop() { }
        public void Press(string control) { }
        public void Release(string control) { }
        public void Move(string control, float x, float y) { }
    }
}
