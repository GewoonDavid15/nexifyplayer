namespace Nexify.Presentation;

/// <summary>What kind of control has keyboard focus, as far as the player shortcuts (spec 3.6) are concerned.</summary>
public enum FocusedControl
{
    /// <summary>Anything else: buttons, the window itself, ...</summary>
    Other,

    /// <summary>A text field (also the text box of an editable combo box).</summary>
    TextInput,

    /// <summary>A menu item, a combo box item or an open drop-down.</summary>
    Menu,

    /// <summary>A form control that uses Space and the arrows itself: radio button, slider, closed combo box.</summary>
    FormControl,

    /// <summary>A list or one of its items: the arrows move the selection.</summary>
    List,
}

/// <summary>The kinds of player shortcut keys (all without modifiers).</summary>
public enum ShortcutKey
{
    /// <summary>Space: play/pause.</summary>
    Space,

    /// <summary>Left/Right seek, Up/Down change the volume.</summary>
    Arrow,

    /// <summary>M, N, P: mute, next, previous.</summary>
    Letter,
}

/// <summary>Decides whether a player shortcut may take a key or the focused control needs it itself (spec 3.6).</summary>
public static class ShortcutPolicy
{
    public static bool IsAllowed(FocusedControl focused, ShortcutKey key) => focused switch
    {
        FocusedControl.TextInput or FocusedControl.Menu => false,
        FocusedControl.FormControl => key == ShortcutKey.Letter,
        FocusedControl.List => key != ShortcutKey.Arrow,
        _ => true,
    };
}
