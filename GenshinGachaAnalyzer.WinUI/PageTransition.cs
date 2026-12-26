using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI.ViewManagement;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    readonly UISettings systemUi = new();
    Grid pageHost = null!;
    int displayedPage;
    Storyboard? pageEntrance, pageExit;
    Grid? stagedPage;
    bool exitComplete;

    void SwitchPage()
    {
        // Retain the sidebar, its loaded portrait and scroll position across navigation.
        bool section = displayedPage == page;
        if (!section)
        {
            navigationSlots[displayedPage].Child = NavigationEntry(displayedPage);
            var slot = navigationSlots[page];
            var focus = ((Button)slot.Child).FocusState;
            var selected = NavigationEntry(page);
            slot.Child = selected;
            if (focus == FocusState.Keyboard) selected.Focus(focus);
            displayedPage = page;
        }

        if (!pageHost.IsLoaded || !systemUi.AnimationsEnabled || section)
        {
            bool animateSection = section && pageHost.IsLoaded && systemUi.AnimationsEnabled;
            CancelPageTransition();
            pageHost.Children.Clear();
            var content = BuildPage();
            pageHost.Children.Add(content);
            if (animateSection) EnterPage(content, true);
            return;
        }

        // Fade the host, not the current child's animated opacity. An interrupted
        // entrance can finish naturally without jumping back to full brightness.
        if (pageExit == null)
        {
            var exit = new Storyboard();
            Animate(exit, pageHost, "Opacity", 1, 0, pageEntrance == null ? 300 : 160, EasingMode.EaseIn);
            exit.Completed += (_, _) =>
            {
                if (pageExit != exit) return;
                exitComplete = true;
                RevealStagedPage();
            };
            pageHost.IsHitTestVisible = false;
            pageExit = exit;
            exit.Begin();
        }

        // Reuse the running exit on rapid clicks. Only the latest destination
        // may replace the visible page, even if an earlier Loaded fires late.
        if (stagedPage != null)
        {
            stagedPage.Loaded -= StagedPageLoaded;
            pageHost.Children.Remove(stagedPage);
            stagedPage = null;
        }
        var transition = pageExit;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (pageExit != transition || stagedPage != null) return;
            var next = BuildPage();
            next.Opacity = 0;
            next.Loaded += StagedPageLoaded;
            stagedPage = next;
            pageHost.Children.Add(next);
        });
    }

    void StagedPageLoaded(object sender, RoutedEventArgs args)
    {
        if (ReferenceEquals(sender, stagedPage)) RevealStagedPage();
    }

    void RevealStagedPage()
    {
        if (!exitComplete || stagedPage is not { IsLoaded: true } next) return;
        CancelPageTransition();
        pageHost.Children.RemoveAt(0);
        EnterPage(next, false);
    }

    void CancelPageTransition()
    {
        if (stagedPage != null) stagedPage.Loaded -= StagedPageLoaded;
        stagedPage = null;
        exitComplete = false;
        var exit = pageExit;
        pageExit = null;
        exit?.Stop();
        if (exit != null) pageHost.IsHitTestVisible = true;
        FinishPageEntrance();
    }

    void EnterPage(Grid content, bool section)
    {
        // All main pages use the same full-size entrance.
        int duration = section ? 320 : 600;
        var motion = new CompositeTransform();
        content.RenderTransform = motion;
        content.Opacity = 0;
        var entrance = new Storyboard();
        Animate(entrance, content, "Opacity", 0, 1, section ? 260 : duration);
        Animate(entrance, motion, "TranslateY", section ? 16 : 40, 0, duration);
        entrance.Completed += (_, _) => { if (pageEntrance == entrance) FinishPageEntrance(); };
        pageEntrance = entrance;
        entrance.Begin();
    }

    static void Animate(Storyboard board, DependencyObject target, string property, double from, double to,
        int ms, EasingMode easing = EasingMode.EaseOut)
    {
        var animation = new DoubleAnimation
        {
            From = from, To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new CubicEase { EasingMode = easing }
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        board.Children.Add(animation);
    }

    void FinishPageEntrance()
    {
        if (pageEntrance is not { } entrance) return;
        pageEntrance = null;
        entrance.Stop();
        var current = pageHost.Children[0];
        current.Opacity = 1;
        current.RenderTransform = null;
    }
}
