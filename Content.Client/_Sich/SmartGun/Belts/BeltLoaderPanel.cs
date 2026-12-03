using System.Linq;
using System.Numerics;
using Content.Shared._Sich.SmartGun.Belts;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Sich.SmartGun.Belts;

public sealed class BeltLoaderPanel : BoxContainer
{
    public Func<Control?>? FindHand;
    public Action? OnClose;
    public Action<int, BeltPreset>? OnApply;

    private readonly OptionButton _presets = new() { ToolTip = "Обрати пресет машинки", MaxWidth = 145 };
    private readonly LineEdit _name = new() { HorizontalExpand = true, PlaceHolder = "Назва пресету",
        IsValid = s => s.Length <= SichBeltLoaderComponent.MaxNameLength && !s.Any(char.IsControl) };
    private readonly GridContainer _belt = new() { Columns = 4 };
    private readonly GridContainer _choices = new() { Columns = 3, Visible = false };
    private readonly Button _first = new() { Text = "+", ToolTip = "Додати на початок" };
    private readonly Button _last = new() { Text = "+", ToolTip = "Додати в кінець" };
    private readonly Button _save = new() { Text = "Застосувати", Disabled = true };
    private readonly CheckBox _custom = new() { Text = "Свій колір" };
    private readonly Slider[] _channels = new Slider[3];
    private readonly BeltMarkSample _sample = new();
    private readonly Label _count = new();
    private readonly BeltPointer _pointer = new();
    private BeltPreset[] _drafts = [];
    private readonly List<SmartRound> _cycle = [];
    private int _slot;
    private bool _prepend;
    private Vector2? _anchor;

    public BeltLoaderPanel()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 0;
        MinWidth = 340;
        LayoutContainer.SetGrowHorizontal(this, LayoutContainer.GrowDirection.Both);
        LayoutContainer.SetGrowVertical(this, LayoutContainer.GrowDirection.Begin);
        var body = new PanelContainer { MouseFilter = MouseFilterMode.Stop,
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#252c32"),
                ContentMarginLeftOverride = 6, ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 4, ContentMarginBottomOverride = 4 } };
        AddChild(body);
        AddChild(_pointer);
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        body.AddChild(column);

        var close = new Button { Text = "×", ToolTip = "Закрити без застосування" };
        close.OnPressed += _ => OnClose?.Invoke();
        var header = new BoxContainer { Children = { _presets, _name, close } };
        column.AddChild(header);
        for (var i = 0; i < SichBeltLoaderComponent.PresetCount; i++)
            _presets.AddItem($"Пресет {i + 1}", i);
        _presets.OnItemSelected += e =>
        {
            if (_drafts.Length == 0)
                return;
            _drafts[_slot] = Draft();
            Select(e.Id);
        };

        var left = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        left.AddChild(_count);
        var beltRow = new BoxContainer { Children = { _first, _belt, _last } };
        _first.VerticalAlignment = _last.VerticalAlignment = VAlignment.Center;
        left.AddChild(beltRow);
        left.AddChild(_choices);
        _first.OnPressed += _ => ShowChoices(true);
        _last.OnPressed += _ => ShowChoices(false);
        foreach (var kind in Enum.GetValues<SmartRound>())
        {
            var button = RoundButton(kind, SmartAmmo.Get(kind).Name);
            button.OnPressed += _ =>
            {
                if (_cycle.Count >= SichBeltLoaderComponent.MaxCycle)
                    return;
                _cycle.Insert(_prepend ? 0 : _cycle.Count, kind);
                _choices.Visible = false;
                DrawCycle();
            };
            _choices.AddChild(button);
        }

        var right = new BoxContainer { Orientation = LayoutOrientation.Vertical, MinWidth = 108 };
        right.AddChild(new BoxContainer { Children = { _sample, _custom } });
        var colors = new[] { "R", "G", "B" };
        for (var i = 0; i < _channels.Length; i++)
        {
            var slider = new Slider { MinValue = 0, MaxValue = 255, Rounded = true,
                HorizontalExpand = true, MinHeight = 14 };
            _channels[i] = slider;
            slider.OnValueChanged += _ => UpdateMark();
            right.AddChild(new BoxContainer { Children = { new Label { Text = colors[i], MinWidth = 12 }, slider } });
        }
        _custom.OnToggled += _ => UpdateMark();
        right.AddChild(_save);
        _save.OnPressed += _ =>
        {
            if (_drafts.Length == 0 || _cycle.Count == 0 || string.IsNullOrWhiteSpace(_name.Text))
                return;
            OnApply?.Invoke(_slot, Draft());
            OnClose?.Invoke();
        };
        _name.OnTextChanged += _ => UpdateSave();
        column.AddChild(new BoxContainer { SeparationOverride = 8, Children = { left, right } });
    }

    public void Load(BeltCycleState state)
    {
        _drafts = (BeltPreset[]) state.Presets.Clone();
        Select(state.ActiveSlot);
    }

    private void Select(int slot)
    {
        _slot = slot;
        for (var i = 0; i < _drafts.Length; i++)
            _presets.SetItemText(i, $"{i + 1} · {_drafts[i].Name}");
        _presets.SelectId(slot);
        var preset = _drafts[slot];
        _name.Text = preset.Name;
        _cycle.Clear();
        _cycle.AddRange(preset.Cycle);
        _choices.Visible = false;
        var rgb = preset.MarkRgb < 0 ? 0x81B8AB : preset.MarkRgb;
        for (var i = 0; i < _channels.Length; i++)
            _channels[i].SetValueWithoutEvent((rgb >> (16 - 8 * i)) & 255);
        _custom.Pressed = preset.MarkRgb >= 0;
        DrawCycle();
    }

    private int Rgb => ((int) _channels[0].Value << 16) | ((int) _channels[1].Value << 8) | (int) _channels[2].Value;

    private BeltPreset Draft() => new()
    {
        Name = _name.Text.Trim(), Cycle = _cycle.ToArray(), MarkRgb = _custom.Pressed ? Rgb : -1,
    };

    private void ShowChoices(bool first)
    {
        _choices.Visible = !_choices.Visible || _prepend != first;
        _prepend = first;
    }

    private static ContainerButton RoundButton(SmartRound kind, string tooltip)
    {
        var ammo = SmartAmmo.Get(kind);
        var button = new ContainerButton { ToolTip = tooltip, StyleBoxOverride = new StyleBoxEmpty(), MinWidth = 26 };
        const string sprites = "/Textures/_Sich/Interface/SmartBelt/";
        var icon = new Control { HorizontalAlignment = HAlignment.Center, Children =
        {
            new TextureRect { TexturePath = sprites + "cartridge.png" },
            new TextureRect { TexturePath = sprites + "tip.png", Modulate = ammo.Color, Visible = kind != SmartRound.Standard },
        } };
        button.AddChild(new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 0,
            Children = { icon, new Label { Text = ammo.Label, HorizontalAlignment = HAlignment.Center } } });
        return button;
    }

    private void DrawCycle()
    {
        _belt.DisposeAllChildren();
        for (var i = 0; i < _cycle.Count; i++)
        {
            var index = i;
            var kind = _cycle[i];
            var button = RoundButton(kind, $"{i + 1}. {SmartAmmo.Get(kind).Name} · прибрати");
            button.OnPressed += _ => { _cycle.RemoveAt(index); DrawCycle(); };
            _belt.AddChild(button);
        }
        _first.Disabled = _last.Disabled = _cycle.Count >= SichBeltLoaderComponent.MaxCycle;
        _count.Text = $"Цикл  {_cycle.Count}/{SichBeltLoaderComponent.MaxCycle}";
        UpdateMark();
        UpdateSave();
    }

    private void UpdateMark()
    {
        foreach (var slider in _channels)
            slider.Disabled = !_custom.Pressed;
        bool hasSpecial = _cycle.Any(k => k != SmartRound.Standard);
        var first = _cycle.FirstOrDefault();
        _sample.Ink = _custom.Pressed && hasSpecial
            ? new Color((byte) _channels[0].Value, (byte) _channels[1].Value, (byte) _channels[2].Value)
            : first == SmartRound.Standard ? null : SmartAmmo.Get(first).Color;
        _sample.ToolTip = !hasSpecial ? "Звичайні набої без мітки" :
            _custom.Pressed ? "Власна мітка стрічки" : "Штатна мітка наступного набою";
    }

    private void UpdateSave() => _save.Disabled = _cycle.Count == 0 || string.IsNullOrWhiteSpace(_name.Text);

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Parent == null)
            return;
        var hand = FindHand?.Invoke();
        var target = hand == null ? new Vector2(Parent.Width / 2, Parent.Height) :
            hand.GlobalPosition - Parent.GlobalPosition + new Vector2(hand.Width / 2, 0);
        // Anchor the bottom edge. Opening the palette grows the panel upward in
        // the same layout pass, so the pointer stays on the hand.
        var half = Math.Min(DesiredSize.X, Parent.Width) / 2;
        var x = Math.Clamp(target.X, half, Parent.Width - half);
        var anchor = new Vector2(MathF.Round(x), MathF.Round(Math.Max(DesiredSize.Y, target.Y)));
        _pointer.TipX = target.X - anchor.X + DesiredSize.X / 2;
        if (_anchor == anchor)
            return;
        _anchor = anchor;
        LayoutContainer.SetMarginLeft(this, anchor.X);
        LayoutContainer.SetMarginRight(this, anchor.X);
        LayoutContainer.SetMarginTop(this, anchor.Y);
        LayoutContainer.SetMarginBottom(this, anchor.Y);
    }
}

internal sealed class BeltMarkSample : Control
{
    protected override Vector2 MeasureOverride(Vector2 availableSize) => new(22, 22);
    public Color? Ink;
    protected override void Draw(DrawingHandleScreen handle)
    {
        var center = (Vector2) PixelSize / 2;
        handle.DrawCircle(center, 8 * UIScale, Color.FromHex("#92989A"));
        handle.DrawCircle(center, 6 * UIScale, Ink ?? Color.FromHex("#34393D"));
    }
}

internal sealed class BeltPointer : Control
{
    public float TipX;
    protected override Vector2 MeasureOverride(Vector2 availableSize) => new(12, 7);
    protected override void Draw(DrawingHandleScreen handle)
    {
        var x = Math.Clamp(TipX, 7, Math.Max(7, Width - 7));
        for (var i = 0; i < 7; i++)
            handle.DrawRect(new UIBox2((x - 7 + i) * UIScale, i * UIScale,
                (x + 7 - i) * UIScale, (i + 1) * UIScale), Color.FromHex("#252c32"));
    }
}
