using System.Windows;
using Overjoyed.Core;

namespace Overjoyed.App;

// The main window's side of layouts (task A6): loading them from the user's folder plus the samples, and opening the
// layout editor. Kept in its own file so MainWindow.xaml.cs stays small.
public partial class MainWindow
{
    /// <summary>
    /// (Re)load every layout and pick the one called selectName (any letter case), else the first. Files that couldn't
    /// be read are named in the status line; the others still load. Returns true if it put something in the status line.
    /// </summary>
    private bool LoadLayouts(string? selectName = null)
    {
        var result = _store.LoadAll();
        var layouts = result.Layouts;
        LayoutPicker.ItemsSource = layouts;
        LayoutPicker.SelectedItem = result.Find(selectName)?.Layout ?? layouts.FirstOrDefault();

        if (result.DescribeProblems() is { } problems)
            AddStatus(problems);
        else if (layouts.Count == 0)
            AddStatus($"No layouts yet. Press Edit layouts to make one. They're saved in {_store.UserFolder}.");
        else
            return false;
        return true;
    }

    private void EditLayouts_Click(object sender, RoutedEventArgs e)
    {
        if (_engine is not null) return; // the button is disabled while running, this is just in case

        var selected = (LayoutPicker.SelectedItem as Layout)?.Name;
        var editor = new LayoutEditorWindow(this, TextSize, _store, AppModules.CreateInputs(_dial), selected);
        editor.ShowDialog();

        // Clears an old "could not read" message; when there was none, there's nothing new to say.
        if (!LoadLayouts(editor.NameToSelect) && Status.Text != "Stopped.") SetStatus("Stopped.");
    }
}
