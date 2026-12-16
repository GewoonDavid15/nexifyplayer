using Xunit;

namespace Nexify.Presentation.Tests;

public sealed class ShortcutPolicyTests
{
    [Theory]
    [InlineData(ShortcutKey.Space)]
    [InlineData(ShortcutKey.Arrow)]
    [InlineData(ShortcutKey.Letter)]
    public void Other_AllowsEveryShortcut(ShortcutKey key)
        => Assert.True(ShortcutPolicy.IsAllowed(FocusedControl.Other, key));

    [Theory]
    [InlineData(FocusedControl.TextInput, ShortcutKey.Space)]
    [InlineData(FocusedControl.TextInput, ShortcutKey.Arrow)]
    [InlineData(FocusedControl.TextInput, ShortcutKey.Letter)]
    [InlineData(FocusedControl.Menu, ShortcutKey.Space)]
    [InlineData(FocusedControl.Menu, ShortcutKey.Arrow)]
    [InlineData(FocusedControl.Menu, ShortcutKey.Letter)]
    public void TextInputAndMenus_BlockEveryShortcut(FocusedControl focused, ShortcutKey key)
        => Assert.False(ShortcutPolicy.IsAllowed(focused, key));

    [Fact]
    public void FormControl_KeepsSpaceAndArrows_ButAllowsLetters()
    {
        Assert.False(ShortcutPolicy.IsAllowed(FocusedControl.FormControl, ShortcutKey.Space));
        Assert.False(ShortcutPolicy.IsAllowed(FocusedControl.FormControl, ShortcutKey.Arrow));
        Assert.True(ShortcutPolicy.IsAllowed(FocusedControl.FormControl, ShortcutKey.Letter));
    }

    [Fact]
    public void List_KeepsArrowsForMovingTheSelection_ButAllowsSpaceAndLetters()
    {
        Assert.False(ShortcutPolicy.IsAllowed(FocusedControl.List, ShortcutKey.Arrow));
        Assert.True(ShortcutPolicy.IsAllowed(FocusedControl.List, ShortcutKey.Space));
        Assert.True(ShortcutPolicy.IsAllowed(FocusedControl.List, ShortcutKey.Letter));
    }
}
