using Overjoyed.Core;

namespace Overjoyed.Core.Tests;

public class AutoSwitcherTests
{
    private readonly Layout _notepad = new() { Name = "Keyboard test (Notepad)", Games = { "notepad" } };
    private readonly Layout _game = new() { Name = "Shotgun King", Games = { "ShotgunKing", "ShotgunKing-Demo" } };
    private readonly Layout _plain = new() { Name = "Plain" }; // no games
    private readonly List<Layout> _layouts;
    private readonly AutoSwitcher _switcher = new("Overjoyed.App");

    public AutoSwitcherTests() => _layouts = new() { _plain, _notepad, _game };

    [Fact]
    public void A_program_with_a_layout_switches_to_it()
    {
        var decision = _switcher.Decide("notepad", _layouts, _game);

        Assert.Equal(AutoSwitchAction.Switch, decision.Action);
        Assert.True(decision.ShouldSwitch);
        Assert.Same(_notepad, decision.Layout);
        Assert.Equal("notepad", decision.ProcessName);
        Assert.Equal("Notepad is in front: Keyboard test (Notepad).", decision.Message);
    }

    [Theory]
    [InlineData("NOTEPAD")]
    [InlineData("Notepad")]
    [InlineData(" notepad ")]
    public void Process_names_match_ignoring_case_and_spaces(string name)
    {
        var decision = _switcher.Decide(name, _layouts, _plain);

        Assert.True(decision.ShouldSwitch);
        Assert.Same(_notepad, decision.Layout);
    }

    [Fact]
    public void Any_of_a_layouts_games_switches_to_it()
    {
        var decision = _switcher.Decide("ShotgunKing-Demo", _layouts, _notepad);

        Assert.True(decision.ShouldSwitch);
        Assert.Same(_game, decision.Layout);
        Assert.Equal("ShotgunKing-Demo is in front: Shotgun King.", decision.Message);
    }

    [Fact]
    public void Switches_with_no_active_layout()
    {
        var decision = _switcher.Decide("notepad", _layouts, active: null);

        Assert.True(decision.ShouldSwitch);
        Assert.Same(_notepad, decision.Layout);
    }

    [Fact]
    public void The_active_layout_is_not_switched_to_again()
    {
        var decision = _switcher.Decide("ShotgunKing", _layouts, _game);

        Assert.Equal(AutoSwitchAction.AlreadyActive, decision.Action);
        Assert.False(decision.ShouldSwitch);
        Assert.Same(_game, decision.Layout);
        Assert.Equal("ShotgunKing is in front: already using Shotgun King.", decision.Message);
    }

    [Fact]
    public void Another_program_keeps_the_current_layout()
    {
        // Alt-tabbing to Discord mid-game mustn't drop the game's layout.
        var decision = _switcher.Decide("Discord", _layouts, _game);

        Assert.Equal(AutoSwitchAction.Keep, decision.Action);
        Assert.False(decision.ShouldSwitch);
        Assert.Same(_game, decision.Layout);
        Assert.Equal("Discord is in front: no layout for it, keeping Shotgun King.", decision.Message);
    }

    [Fact]
    public void Another_program_with_no_active_layout_keeps_none()
    {
        var decision = _switcher.Decide("discord", _layouts, active: null);

        Assert.Equal(AutoSwitchAction.Keep, decision.Action);
        Assert.Null(decision.Layout);
        Assert.Equal("Discord is in front: no layout for it.", decision.Message);
    }

    [Theory]
    [InlineData("Overjoyed.App")]
    [InlineData("overjoyed.app")]
    public void Overjoyed_itself_is_ignored_even_if_a_layout_lists_it(string name)
    {
        var layouts = new List<Layout>(_layouts) { new() { Name = "Odd", Games = { "Overjoyed.App" } } };

        var decision = _switcher.Decide(name, layouts, _game);

        Assert.Equal(AutoSwitchAction.Ignore, decision.Action);
        Assert.False(decision.ShouldSwitch);
        Assert.Same(_game, decision.Layout);
        Assert.Equal("Overjoyed is in front: layout unchanged.", decision.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void No_name_is_ignored(string? name)
    {
        var decision = _switcher.Decide(name, _layouts, _game);

        Assert.Equal(AutoSwitchAction.Ignore, decision.Action);
        Assert.Same(_game, decision.Layout);
    }

    [Fact]
    public void Without_an_own_process_name_nothing_extra_is_ignored()
    {
        var decision = new AutoSwitcher().Decide("notepad", _layouts, _game);

        Assert.True(decision.ShouldSwitch);
    }

    [Fact]
    public void When_two_layouts_list_a_game_the_first_one_wins()
    {
        var second = new Layout { Name = "Notepad 2", Games = { "notepad" } };
        _layouts.Add(second);

        var decision = _switcher.Decide("notepad", _layouts, _game);

        Assert.Same(_notepad, decision.Layout);
    }

    [Fact]
    public void The_layout_in_use_stays_if_it_lists_the_program_too()
    {
        // Two layouts for one game (say, dial and gamepad versions): the one the user picked must stay.
        var second = new Layout { Name = "Notepad, gamepad version", Games = { "notepad" } };
        var layouts = _layouts.Append(second).ToList();

        var decision = _switcher.Decide("notepad", layouts, second);

        Assert.Equal(AutoSwitchAction.AlreadyActive, decision.Action);
        Assert.Same(second, decision.Layout);
        Assert.False(decision.ShouldSwitch);
    }

    [Theory]
    [InlineData("notepad.exe")]
    [InlineData("Notepad.EXE")]
    [InlineData(" notepad ")]
    public void Exe_and_spaces_in_the_layouts_games_still_match(string listed)
    {
        var layout = new Layout { Name = "Typed from Task Manager", Games = { listed } };

        var decision = _switcher.Decide("notepad", new[] { layout }, _game);

        Assert.True(decision.ShouldSwitch);
        Assert.Same(layout, decision.Layout);
    }

    [Fact]
    public void An_exe_in_the_process_name_still_matches() =>
        Assert.Same(_notepad, _switcher.Decide("notepad.exe", _layouts, _game).Layout);

    [Fact]
    public void A_games_entry_of_just_exe_matches_nothing() =>
        Assert.False(GameNames.Lists(new Layout { Games = { ".exe" } }, ".exe"));

    [Fact]
    public void No_layouts_means_keep()
    {
        var decision = _switcher.Decide("notepad", Array.Empty<Layout>(), _game);

        Assert.Equal(AutoSwitchAction.Keep, decision.Action);
    }

    [Fact]
    public void A_games_entry_with_exe_twice_matches_that_program()
    {
        var layout = new Layout { Name = "Odd", Games = { "Setup.exe.exe" } };
        Assert.True(GameNames.Lists(layout, "Setup.exe.exe")); // used to normalise the name twice and never match
        Assert.False(GameNames.Lists(layout, "Other"));
    }
}
