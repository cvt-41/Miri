using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Miri.Core;

namespace Miri.App;

/// <summary>The papers found so far, the newest shown first, in either language.</summary>
internal sealed class NotebookWindow : Window
{
    private static NotebookWindow? _open;
    private static readonly System.Windows.Media.FontFamily PawWriting = new(new Uri(System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "fonts") + "/"), "./#Charm, Segoe UI");

    private readonly List<ExtrasText> _papers;
    private readonly List<List<ExtrasText>> _backs;
    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, FontSize = 17, LineHeight = 30, MinHeight = 120 };
    private readonly TextBlock _page = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
    private readonly Button _back, _next, _over, _language, _close;
    private int _at;
    private bool _english, _turned;

    public static void Open(List<ExtrasText> papers, List<List<ExtrasText>> backs, MiriSettings settings)
    {
        _open?.Close();
        _open = new NotebookWindow(papers, backs, settings);
        _open.Closed += (s, _) => { if (ReferenceEquals(_open, s)) _open = null; };
        _open.Show();
        _open.Activate();
    }

    private NotebookWindow(List<ExtrasText> papers, List<List<ExtrasText>> backs, MiriSettings settings)
    {
        _papers = papers;
        _backs = backs;
        _at = papers.Count - 1;
        _english = settings.TetEnglish;

        Title = "Miri";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        SetResourceReference(ForegroundProperty, "TextBrush");

        _back = Press("<", () => Turn(-1));
        _next = Press(">", () => Turn(1));
        _over = Press("", () => { _turned = !_turned; Fill(); });
        _language = Press("", () => { _english = !_english; Fill(); });
        _close = Press("", Close);
        _close.IsCancel = true;
        var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        foreach (UIElement e in new UIElement[] { _back, _page, _next }) { DockPanel.SetDock(e, Dock.Left); bar.Children.Add(e); }
        foreach (UIElement e in new UIElement[] { _close, _language, _over }) { DockPanel.SetDock(e, Dock.Right); bar.Children.Add(e); }

        var stack = new StackPanel();
        stack.Children.Add(_text);
        stack.Children.Add(bar);
        Content = new PixelPanel { Pixel = 3, Padding = new Thickness(20, 16, 20, 14), Child = stack };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } };
        Fill();
    }

    private static Button Press(string label, Action what)
    {
        var b = new Button { Content = label };
        b.SetResourceReference(StyleProperty, "PixelButton");
        b.Click += (_, _) => what();
        return b;
    }

    private void Turn(int by)
    {
        _at = Math.Clamp(_at + by, 0, _papers.Count - 1);
        _turned = false;
        Fill();
    }

    private void Fill()
    {
        List<string> In(ExtrasText t) => _english ? t.En : t.Vi;
        var back = _at < _backs.Count ? _backs[_at] : [];
        _text.Text = _turned ? string.Join("\n", back.Select(t => "- " + string.Join(" ", In(t)))) : string.Join("\n", In(_papers[_at]));
        _text.FontFamily = _turned ? PawWriting : FontFamily;
        _over.Visibility = back.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _over.Content = _turned ? (_english ? "Front" : "Mặt trước") : (_english ? "Back" : "Mặt sau");
        _page.Text = $"{_at + 1} / {_papers.Count}";
        _back.Visibility = _at > 0 ? Visibility.Visible : Visibility.Hidden;
        _next.Visibility = _at < _papers.Count - 1 ? Visibility.Visible : Visibility.Hidden;
        _page.Visibility = _papers.Count > 1 ? Visibility.Visible : Visibility.Hidden;
        _language.Content = _english ? "Tiếng Việt" : "English";
        _close.Content = _english ? "Close" : "Đóng";
    }
}
