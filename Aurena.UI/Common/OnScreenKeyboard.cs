// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Avalonia.Layout;

namespace Aurena.UI.Common;

// A touch on-screen keyboard for kiosks where no physical keyboard is attached. Keys are not
// focusable, so the target TextBox keeps focus; each key edits the currently-focused TextBox at its
// caret. Toggles between letters and symbols, with a sticky shift for capitals.
internal sealed class OnScreenKeyboard : UserControl
{
    private static readonly string[] LetterRows = ["qwertyuiop", "asdfghjkl", "zxcvbnm"];
    private static readonly string[] SymbolRows = ["1234567890", "@#$_&-+()/", "*\"':;!?,."];

    private readonly StackPanel _root;
    private bool _shift;
    private bool _symbols;

    public OnScreenKeyboard()
    {
        _root = new StackPanel
        {
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Content = _root;
        Build();
    }

    // The TextBox this keyboard edits. When set, keys edit it directly regardless of focus (so it
    // works from inside a flyout); when null, it falls back to the currently-focused TextBox.
    public TextBox? Target { get; set; }

    private void Build()
    {
        _root.Children.Clear();

        var rows = _symbols ? SymbolRows : LetterRows;
        foreach (var row in rows)
        {
            var rowPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            foreach (var ch in row)
            {
                var display = _shift && !_symbols ? char.ToUpperInvariant(ch) : ch;
                rowPanel.Children.Add(Key(display.ToString(), () => OnCharacter(display.ToString()), 44));
            }

            _root.Children.Add(rowPanel);
        }

        var bottom = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        if (!_symbols)
        {
            bottom.Children.Add(Key(_shift ? "⇪" : "⇧", ToggleShift, 64));
        }

        bottom.Children.Add(Key(_symbols ? "ABC" : "123", ToggleSymbols, 64));
        bottom.Children.Add(Key("space", () => OnCharacter(" "), 200));
        bottom.Children.Add(Key("⌫", Backspace, 64));
        _root.Children.Add(bottom);
    }

    private static Button Key(string text, Action onClick, double width)
    {
        var button = new Button
        {
            Content = text,
            Focusable = false,
            Width = width,
            Height = 44,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        button.Click += (_, _) => onClick();
        return button;
    }

    private void ToggleShift()
    {
        _shift = !_shift;
        Build();
    }

    private void ToggleSymbols()
    {
        _symbols = !_symbols;
        Build();
    }

    private void OnCharacter(string text)
    {
        var target = FocusedTextBox();
        if (target is null)
        {
            return;
        }

        var current = target.Text ?? string.Empty;
        var caret = Math.Clamp(target.CaretIndex, 0, current.Length);
        target.Text = current.Insert(caret, text);
        target.CaretIndex = caret + text.Length;

        if (_shift && !_symbols)
        {
            _shift = false;
            Build();
        }
    }

    private void Backspace()
    {
        var target = FocusedTextBox();
        var current = target?.Text;
        if (target is null || string.IsNullOrEmpty(current))
        {
            return;
        }

        var caret = Math.Clamp(target.CaretIndex, 0, current.Length);
        if (caret == 0)
        {
            return;
        }

        target.Text = current.Remove(caret - 1, 1);
        target.CaretIndex = caret - 1;
    }

    private TextBox? FocusedTextBox()
        => Target ?? TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as TextBox;
}