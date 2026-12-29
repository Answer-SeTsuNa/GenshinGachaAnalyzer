using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.System;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    enum ModalResult { Cancel, Primary }

    sealed class ModalHandle(Action dismiss, Button? primary, Action? onCancel)
    {
        readonly TaskCompletionSource<ModalResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ModalResult> Result => completion.Task;
        public bool IsPrimaryEnabled { set { if (primary != null) primary.IsEnabled = value; } }

        public void Close(ModalResult result = ModalResult.Cancel, bool userAction = false)
        {
            if (!completion.TrySetResult(result)) return;
            dismiss();
            // Only a user dismissal should interrupt pending network requests.
            if (userAction && result == ModalResult.Cancel) onCancel?.Invoke();
        }
    }

    Grid? activeModal;
    bool redrawAfterModal;

    ModalHandle ShowModal(string title, UIElement content, string? primaryText = null,
        string closeText = "取消", bool primaryEnabled = true, string hint = "",
        string glyph = "\uE946", double width = 480, Action? onCancel = null,
        Control? initialFocus = null)
    {
        var previousFocus = FocusManager.GetFocusedElement(root.XamlRoot) as Control;
        var overlay = new Grid
        {
            Background = Paint("090910", dark ? (byte)150 : (byte)100),
            Padding = new(16),
            TabFocusNavigation = KeyboardNavigationMode.Cycle
        };
        AutomationProperties.SetName(overlay, title);
        ModalHandle handle = null!;
        void Cancel() => handle.Close(userAction: true);
        var closeTop = Tool("\uE711", "关闭", Cancel);
        closeTop.Width = closeTop.Height = 32;
        closeTop.Padding = new(0);
        closeTop.Content = Icon("\uE711", Sub, 13);

        var badge = Box(Icon(glyph, Accent, 19), Tint, 20);
        badge.Width = badge.Height = 40;
        badge.VerticalAlignment = V.Center;
        var header = GridOf("a * a", 12, badge, Text(title, 20, Ink, true, true), closeTop);
        header.Padding = new(24, 20, 18, 16);

        Button ActionButton(string label, Action click, bool filled)
        {
            var button = ButtonOf(label, click, filled);
            button.FontWeight = FontWeights.SemiBold;
            button.MinWidth = 96;
            button.MinHeight = 36;
            button.Padding = new(16, 7, 16, 7);
            AutomationProperties.SetName(button, label);
            return button;
        }
        bool single = primaryText == null;
        var close = ActionButton(closeText, Cancel, single && onCancel == null);
        Button? primary = primaryText == null ? null :
            ActionButton(primaryText, () => handle.Close(ModalResult.Primary), true);
        if (primary != null) primary.IsEnabled = primaryEnabled;
        var footer = primary == null
            ? GridOf("* a", 12, Note(hint), close)
            : GridOf("* a a", 8, Note(hint), close, primary);
        footer.Padding = new(24, 18, 24, 22);

        var body = content as ScrollViewer ?? Scroll(content);
        body.HorizontalContentAlignment = H.Stretch;
        body.Margin = new(24, 0, 24, 0);
        var wash = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.75, .9) };
        wash.GradientStops.Add(new() { Color = ColorOf(Blend(Surface, Skin.Trim, dark ? .10 : .08)) });
        wash.GradientStops.Add(new() { Color = ColorOf(Surface), Offset = .65 });
        var card = new Border
        {
            MaxWidth = width, MaxHeight = 740,
            VerticalAlignment = V.Center, HorizontalAlignment = H.Stretch,
            Background = wash, BorderBrush = Paint(Accent, 60),
            BorderThickness = new(1), CornerRadius = new(18),
            Child = Rows("a * a", 0, header, body, footer)
        };
        overlay.Children.Add(card);
        activeModal = overlay;
        if (busyIndicator != null) busyIndicator.IsActive = false;
        handle = new ModalHandle(() =>
        {
            root.Children.Remove(overlay);
            activeModal = null;
            if (busyIndicator != null) busyIndicator.IsActive = true;
            if (redrawAfterModal) { redrawAfterModal = false; Draw(); }
            if (previousFocus is { IsLoaded: true, IsEnabled: true }) previousFocus.Focus(FocusState.Programmatic);
            FinishVersionSwitch();
        }, primary, onCancel);
        overlay.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            Cancel();
        };
        overlay.Loaded += (_, _) =>
        {
            (initialFocus ?? (primary is { IsEnabled: true } ? primary : close)).Focus(FocusState.Programmatic);
            if (!systemUi.AnimationsEnabled) return;
            var move = new CompositeTransform();
            card.RenderTransform = move;
            var entry = new Storyboard();
            Animate(entry, move, "TranslateY", 14, 0, 240);
            Animate(entry, card, "Opacity", 0, 1, 170);
            entry.Begin();
        };
        root.Children.Add(overlay);
        return handle;
    }
}
