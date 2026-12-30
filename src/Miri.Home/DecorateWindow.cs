using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Miri.Home;

internal interface IDecorateHost
{
    string Wall { get; }
    string Floor { get; }
    string Theme { get; }
    bool RoomWallpaper { get; }
    bool LampAtDusk { get; }
    bool Locked { get; }
    bool Reminders { get; }
    bool MiriHere { get; }
    bool Tet { get; }
    event Action? Changed;

    void SetWall(string v);
    void SetFloor(string v);
    void SetTheme(string v);
    void SetRoomWallpaper(bool on);
    void SetLampAtDusk(bool on);
    void SetLocked(bool on);
    void SetReminders(bool on);
    void Add(string kind);
    void CallMiri();
    void ClearRoom();
}

internal sealed class DecoratePanel : Canvas
{
    private const double ArtW = 300;
    private const double ArtH = 238;

    private static readonly SolidColorBrush Outline = Brush(0x5A, 0x5E, 0x6B);
    private static readonly SolidColorBrush Fur = Brush(0xF4, 0xF4, 0xF2);
    private static readonly SolidColorBrush Shade = Brush(0xC9, 0xCD, 0xD6);
    private static readonly SolidColorBrush Lavender = Brush(0xD8, 0xCB, 0xEE);
    private static readonly SolidColorBrush HeartPink = Brush(0xFF, 0x6F, 0x91);
    private static readonly SolidColorBrush HeartDark = Brush(0xD9, 0x4F, 0x72);
    private static readonly SolidColorBrush HeartHi = Brush(0xFF, 0xA5, 0xBA);
    private static readonly SolidColorBrush TileHi = Brush(0xE9, 0xE3, 0xF5);
    private static readonly SolidColorBrush White = Brush(0xFF, 0xFF, 0xFF);
    private static readonly SolidColorBrush TextDark = Brush(0x3A, 0x3D, 0x47);
    private static readonly SolidColorBrush CallOffFill = Brush(0xD5, 0xD8, 0xDF);
    private static readonly SolidColorBrush CallOffShade = Brush(0xB8, 0xBC, 0xC6);
    private static readonly SolidColorBrush CallOffHi = Brush(0xE8, 0xEA, 0xEF);
    private static readonly SolidColorBrush CallOffText = Brush(0x7A, 0x7E, 0x8A);

    private static readonly SolidColorBrush[] WallBrushes =
    [
        Brush(0xFB, 0xF1, 0xE4),
        Brush(0xF9, 0xD5, 0xDC),
        Brush(0xD5, 0xEB, 0xDD),
        Brush(0xD8, 0xCB, 0xEE),
        Brush(0x5B, 0x54, 0x80),
    ];

    private static readonly SolidColorBrush[] FloorBrushes =
    [
        Brush(0xD9, 0xA8, 0x77),
        Brush(0xEA, 0xD9, 0xBF),
        Brush(0xC9, 0xD6, 0xE3),
        Brush(0xC9, 0x8F, 0x9E),
    ];

    private static readonly (string Kind, string Sprite, string Label)[] Items =
    [
        ("bed", "bed", "Bed"),
        ("box", "box", "Box"),
        ("bowl", "bowl_full", "Bowl"),
        ("scratcher", "scratcher", "Post"),
        ("tree", "tree", "Cat tree"),
        ("shelf", "shelf", "Shelf"),
        ("window", "window_day", "Window"),
        ("tv", "tv_on", "TV"),
        ("tank", "tank", "Fish tank"),
        ("lamp", "lamp_off", "Lamp"),
        ("plant", "plant_3", "Plant"),
        ("yarn", "yarn", "Yarn"),
        ("rug", "rug", "Rug"),
        ("bookcase", "bookcase", "Bookcase"),
        ("picture", "picture", "Portrait"),
        ("lights", "lights_a", "Lights"),
    ];

    private static readonly (string Kind, string Sprite, string Label)[] TetItems =
    [
        ("kumquat", "kumquat", "Kumquat"),
        ("peach", "peach", "Peach"),
        ("banhchung", "banhchung", "Bánh chưng"),
        ("goat", "goat", "Goat"),
        ("lixi", "lixi", "Lì xì"),
        ("banner", "banner", "Banner"),
    ];

    private static readonly (string Id, string Label, string Name, int X, int W)[] ThemeButtons =
    [
        ("auto", "Auto", "Auto theme", 210, 22),
        ("everyday", "Everyday", "Everyday theme", 234, 36),
        ("tet", "Tết", "Tết theme", 272, 18),
    ];

    private static readonly string[] HeartRows = ["xx.xx", "xxxxx", ".xxx.", "..x.."];
    private static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas");
    private static readonly ControlTemplate FlatButtonTemplate = CreateFlatTemplate(typeof(Button));
    private static readonly ControlTemplate FlatToggleTemplate = CreateFlatTemplate(typeof(ToggleButton));

    private readonly IDecorateHost _host;
    private readonly int _k;
    private readonly Dictionary<string, TileBox> _tiles = new(StringComparer.Ordinal);
    private readonly List<TileBox> _furnitureTileBoxes = [];
    private readonly List<Button> _furnitureButtons = [];
    private readonly List<Button> _tetButtons = [];
    private readonly List<Button> _swatchButtons = [];
    private readonly Canvas _pageLayer = new();
    private readonly Canvas _tileLayer = new();
    private readonly Button _pageButton;
    private readonly TextBlock _pageText;
    private readonly ToggleButton _wallpaperToggle;
    private readonly PixelBox _wallpaperBox;
    private readonly ToggleButton _duskToggle;
    private readonly PixelBox _duskBox;
    private readonly ToggleButton _lockToggle, _remindToggle;
    private readonly PixelBox _lockBox, _remindBox;
    private readonly Button _callButton;
    private readonly PixelBox _callBox;
    private readonly TextBlock _callText;
    private readonly TextBlock _clearText;
    private readonly DispatcherTimer _clearTimer;

    private string? _highlight;
    private bool _clearArmed;
    private bool _detached;
    private bool _tetPage;
    private bool? _lastTet;
    private bool? _lastPageShown;

    public DecoratePanel(IDecorateHost host, int k)
    {
        _host = host;
        _k = Math.Max(1, k);

        Width = ArtW * _k;
        Height = ArtH * _k;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _clearTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _clearTimer.Tick += (_, _) => DisarmClear();

        // Title bar text and close button.
        PlaceLabel("Decorate Miri's house", 8, 11, 24, bold: true);

        var closeBtn = MakeFlatButton("close", "Close", 278, 2, 18, 18);
        closeBtn.Content = new TextBlock
        {
            Text = "x",
            FontFamily = MonoFont,
            FontSize = 24.0 * _k / 3.0,
            FontWeight = FontWeights.Bold,
            Foreground = TextDark,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6 * _k, 0),
        };
        closeBtn.Click += (_, _) => { DisarmClear(); CloseRequested?.Invoke(); };
        Children.Add(closeBtn);

        PlaceLabel("Click a thing to put it in the room", 8, 30, 15, bold: false);

        // Page toggle button (only mounted during Tết so keyboard/screen reader/hit-testing skip it otherwise).
        _pageText = new TextBlock
        {
            Text = "Tết things",
            FontFamily = MonoFont,
            FontSize = 12.0 * _k / 3.0,
            Foreground = TextDark,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var pageGrid = new Grid { Width = 44 * _k, Height = 12 * _k };
        pageGrid.Children.Add(new PixelBox(44, 12, _k, White, Shade, null, 1));
        pageGrid.Children.Add(_pageText);
        _pageButton = MakeFlatButton("page:tet", "Tết things", 152, 24, 44, 12);
        _pageButton.Content = pageGrid;
        _pageButton.Visibility = Visibility.Collapsed;
        _pageButton.Click += (_, _) =>
        {
            DisarmClear();
            _tetPage = !_tetPage;
            Highlight = null;
            SyncPage();
        };
        Children.Add(_pageLayer);
        Children.Add(_tileLayer);

        // 4x4 catalogue tiles (furniture page and Tết page).
        bool initTet = _host.Tet;
        for (int n = 0; n < Items.Length; n++)
        {
            var (btn, tileBox) = CreateTileButton(Items[n].Kind, Items[n].Sprite, Items[n].Label, n, initTet);
            _furnitureTileBoxes.Add(tileBox);
            _furnitureButtons.Add(btn);
        }
        for (int n = 0; n < TetItems.Length; n++)
        {
            var (btn, _) = CreateTileButton(TetItems[n].Kind, TetItems[n].Sprite, TetItems[n].Label, n, tet: true);
            btn.Visibility = Visibility.Collapsed;
            _tetButtons.Add(btn);
        }

        // Wall swatches.
        PlaceLabel("Walls", 210, 30, 15, bold: true);
        for (int n = 0; n < RoomArt.Walls.Length; n++)
        {
            string wall = RoomArt.Walls[n];
            var btn = MakeFlatButton("wall:" + wall, $"{Cap(wall)} wall", 210 + n * 16, 38, 14, 14);
            btn.Content = new PixelBox(14, 14, _k, WallBrushes[n], null, null, 1);
            ToolTipService.SetShowOnDisabled(btn, true);
            btn.Click += (_, _) => { DisarmClear(); _host.SetWall(wall); RefreshFromHost(); };
            _swatchButtons.Add(btn);
            Children.Add(btn);
        }

        // Floor swatches.
        PlaceLabel("Floor", 210, 65, 15, bold: true);
        for (int n = 0; n < RoomArt.Floors.Length; n++)
        {
            string floor = RoomArt.Floors[n];
            var btn = MakeFlatButton("floor:" + floor, $"{Cap(floor)} floor", 210 + n * 16, 72, 14, 14);
            btn.Content = new PixelBox(14, 14, _k, FloorBrushes[n], null, null, 1);
            ToolTipService.SetShowOnDisabled(btn, true);
            btn.Click += (_, _) => { DisarmClear(); _host.SetFloor(floor); RefreshFromHost(); };
            _swatchButtons.Add(btn);
            Children.Add(btn);
        }

        // Toggles.
        (_wallpaperToggle, _wallpaperBox) = MakeToggle("wallpaper", "Room as wallpaper", 210, 100,
            () => { DisarmClear(); _host.SetRoomWallpaper(!_host.RoomWallpaper); RefreshFromHost(); });
        (_duskToggle, _duskBox) = MakeToggle("dusk", "Lamp on at dusk", 210, 115,
            () => { DisarmClear(); _host.SetLampAtDusk(!_host.LampAtDusk); RefreshFromHost(); });
        (_lockToggle, _lockBox) = MakeToggle("lock", "Lock furniture", 210, 130,
            () => { DisarmClear(); _host.SetLocked(!_host.Locked); RefreshFromHost(); });
        (_remindToggle, _remindBox) = MakeToggle("reminders", "Reminders", 210, 143,
            () => { DisarmClear(); _host.SetReminders(!_host.Reminders); RefreshFromHost(); });

        // Call Miri button.
        _callBox = new PixelBox(80, 18, _k, HeartPink, HeartDark, HeartHi, 1);
        _callText = new TextBlock
        {
            Text = "Call Miri",
            FontFamily = MonoFont,
            FontSize = 18.0 * _k / 3.0,
            FontWeight = FontWeights.Bold,
            Foreground = White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var callGrid = new Grid { Width = 80 * _k, Height = 18 * _k };
        callGrid.Children.Add(_callBox);
        callGrid.Children.Add(_callText);
        _callButton = MakeFlatButton("call", "Call Miri", 210, 156, 80, 18);
        _callButton.Content = callGrid;
        ToolTipService.SetShowOnDisabled(_callButton, true);
        _callButton.Click += (_, _) => { DisarmClear(); _host.CallMiri(); };
        Children.Add(_callButton);

        // Clear the room button.
        _clearText = new TextBlock
        {
            Text = "Clear the room",
            FontFamily = MonoFont,
            FontSize = 15.0 * _k / 3.0,
            Foreground = TextDark,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var clearGrid = new Grid { Width = 80 * _k, Height = 18 * _k };
        clearGrid.Children.Add(new PixelBox(80, 18, _k, White, Shade, null, 1));
        clearGrid.Children.Add(_clearText);
        var clearBtn = MakeFlatButton("clear", "Clear the room", 210, 180, 80, 18);
        clearBtn.Content = clearGrid;
        clearBtn.Click += (_, _) =>
        {
            if (_clearArmed)
            {
                DisarmClear();
                _host.ClearRoom();
            }
            else
            {
                _clearArmed = true;
                _clearText.Text = "Sure? Click again";
                _clearTimer.Stop();
                _clearTimer.Start();
            }
        };
        Children.Add(clearBtn);

        // Theme row (added below Clear the room).
        PlaceLabel("Theme", 210, 206, 15, bold: true);
        foreach (var (id, label, name, x, w) in ThemeButtons)
        {
            string theme = id;
            var grid = new Grid { Width = w * _k, Height = 14 * _k };
            grid.Children.Add(new PixelBox(w, 14, _k, White, Shade, null, 1));
            grid.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = MonoFont,
                FontSize = 13.0 * _k / 3.0,
                Foreground = TextDark,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            var btn = MakeFlatButton("theme:" + theme, name, x, 213, w, 14);
            btn.Content = grid;
            btn.Click += (_, _) => { DisarmClear(); _host.SetTheme(theme); RefreshFromHost(); };
            Children.Add(btn);
        }

        _host.Changed += OnHostChanged;
        RefreshFromHost();
    }

    public string? Highlight
    {
        get => _highlight;
        set
        {
            if (_highlight == value) return;
            if (_highlight != null && _tiles.TryGetValue(_highlight, out var prev)) prev.SetHighlighted(false);
            _highlight = value;
            if (_highlight != null && _tiles.TryGetValue(_highlight, out var next)) next.SetHighlighted(true);
        }
    }

    public event Action? CloseRequested;

    public void Detach()
    {
        if (_detached) return;
        _detached = true;
        _clearTimer.Stop();
        _host.Changed -= OnHostChanged;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.GetPosition(this).Y < 20 * _k && e.LeftButton == MouseButtonState.Pressed)
            Window.GetWindow(this)?.DragMove();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        DrawBox(dc, 0, 0, 300, 238, _k, Fur, Shade, null, 2);
        dc.DrawRectangle(Lavender, null, new Rect(1 * _k, 2 * _k, 297 * _k, 18 * _k));
        dc.DrawRectangle(Outline, null, new Rect(1 * _k, 20 * _k, 298 * _k, 1 * _k));

        int wi = Array.IndexOf(RoomArt.Walls, _host.Wall);
        int fi = Array.IndexOf(RoomArt.Floors, _host.Floor);
        if (_host.Tet) dc.PushOpacity(0.4);
        if (wi >= 0) dc.DrawRectangle(HeartPink, null, new Rect((210 + wi * 16) * _k, 53 * _k, 14 * _k, 2 * _k));
        if (fi >= 0) dc.DrawRectangle(HeartPink, null, new Rect((210 + fi * 16) * _k, 87 * _k, 14 * _k, 2 * _k));
        if (_host.Tet) dc.Pop();

        foreach (var (id, _, _, x, w) in ThemeButtons)
        {
            if (string.Equals(_host.Theme, id, StringComparison.OrdinalIgnoreCase))
            {
                dc.DrawRectangle(HeartPink, null, new Rect(x * _k, 228 * _k, w * _k, 2 * _k));
                break;
            }
        }
    }

    public static int PixelSize(int workW, int workH, double dpi)
    {
        int k = (int)Math.Round(3.0 * dpi, MidpointRounding.AwayFromZero);
        while (k > 2 && (300 * k > workW || 238 * k > workH)) k--;
        return Math.Max(2, k);
    }

    private void OnHostChanged()
    {
        if (_detached) return;
        if (Dispatcher.CheckAccess()) RefreshFromHost();
        else Dispatcher.BeginInvoke(RefreshFromHost);
    }

    private void RefreshFromHost()
    {
        _wallpaperToggle.IsChecked = _host.RoomWallpaper;
        _wallpaperBox.SetHeart(_host.RoomWallpaper);
        _duskToggle.IsChecked = _host.LampAtDusk;
        _duskBox.SetHeart(_host.LampAtDusk);
        _lockToggle.IsChecked = _host.Locked;
        _lockBox.SetHeart(_host.Locked);
        _remindToggle.IsChecked = _host.Reminders;
        _remindBox.SetHeart(_host.Reminders);

        bool miri = _host.MiriHere;
        _callButton.IsEnabled = miri;
        _callButton.ToolTip = miri ? null : "Miri isn't connected";
        _callBox.SetPalette(
            miri ? HeartPink : CallOffFill,
            miri ? HeartDark : CallOffShade,
            miri ? HeartHi : CallOffHi);
        _callText.Foreground = miri ? White : CallOffText;

        bool tet = _host.Tet;
        if (!tet) _tetPage = false;

        if (_lastTet != tet)
        {
            _lastTet = tet;
            foreach (var tb in _furnitureTileBoxes) tb.SetTet(tet);
            foreach (var sw in _swatchButtons)
            {
                sw.IsEnabled = !tet;
                sw.Opacity = tet ? 0.4 : 1.0;
                sw.ToolTip = tet ? "Tết has its own walls and floor" : null;
            }
        }

        SyncPage();
        InvalidateVisual();
    }

    private (Button Button, TileBox TileBox) CreateTileButton(string kind, string spriteName, string label, int n, bool tet)
    {
        int x = 8 + (n % 4) * 48;
        int y = 38 + (n / 4) * 48;

        var tileBox = new TileBox(spriteName, _k, tet);
        _tiles[kind] = tileBox;

        var content = new Grid { Width = 44 * _k, Height = 45 * _k };
        content.Children.Add(tileBox);

        var labelText = new TextBlock
        {
            Text = label,
            FontFamily = MonoFont,
            FontSize = 14.0 * _k / 3.0,
            Foreground = TextDark,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var labelHost = new Border
        {
            Child = labelText,
            Width = 42 * _k,
            Height = Math.Round(17.0 * _k / 3.0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(_k, Math.Round(109.0 * _k / 3.0), 0, 0),
            IsHitTestVisible = false,
        };
        content.Children.Add(labelHost);

        var btn = MakeFlatButton("add:" + kind, label, x, y, 44, 45);
        btn.Content = content;
        btn.Click += (_, _) => { DisarmClear(); _host.Add(kind); };
        btn.MouseEnter += (_, _) => Highlight = kind;
        btn.MouseLeave += (_, _) => { if (_highlight == kind && !btn.IsKeyboardFocused) Highlight = null; };
        btn.GotKeyboardFocus += (_, _) => Highlight = kind;
        btn.LostKeyboardFocus += (_, _) => { if (_highlight == kind && !btn.IsMouseOver) Highlight = null; };
        return (btn, tileBox);
    }

    private void SyncPage()
    {
        bool tet = _host.Tet;
        bool showTetPage = tet && _tetPage;

        if (tet)
        {
            string label = showTetPage ? "Furniture" : "Tết things";
            _pageText.Text = label;
            AutomationProperties.SetName(_pageButton, label);
            _pageButton.Visibility = Visibility.Visible;
            if (!_pageLayer.Children.Contains(_pageButton)) _pageLayer.Children.Add(_pageButton);
        }
        else
        {
            _pageButton.Visibility = Visibility.Collapsed;
            _pageLayer.Children.Remove(_pageButton);
        }

        if (_lastPageShown == showTetPage) return;
        _lastPageShown = showTetPage;

        // Only mount the active page's tiles so hit-testing, keyboard focus, and UIA skip the other page.
        _tileLayer.Children.Clear();
        foreach (var b in _furnitureButtons)
        {
            b.Visibility = showTetPage ? Visibility.Collapsed : Visibility.Visible;
            if (!showTetPage) _tileLayer.Children.Add(b);
        }
        foreach (var b in _tetButtons)
        {
            b.Visibility = showTetPage ? Visibility.Visible : Visibility.Collapsed;
            if (showTetPage) _tileLayer.Children.Add(b);
        }
    }

    private void DisarmClear()
    {
        _clearTimer.Stop();
        if (!_clearArmed) return;
        _clearArmed = false;
        _clearText.Text = "Clear the room";
    }

    private void PlaceLabel(string text, int artX, int artMidY, int drawFontSize, bool bold)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontFamily = MonoFont,
            FontSize = drawFontSize * _k / 3.0,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = TextDark,
            IsHitTestVisible = false,
        };
        double h = drawFontSize * _k / 3.0 * 1.25;
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        SetLeft(tb, artX * _k);
        SetTop(tb, Math.Round(artMidY * _k - (tb.DesiredSize.Height > 0 ? tb.DesiredSize.Height : h) / 2.0));
        Children.Add(tb);
    }

    private Button MakeFlatButton(string id, string name, int artX, int artY, int artW, int artH)
    {
        var btn = new Button
        {
            Width = artW * _k,
            Height = artH * _k,
            Template = FlatButtonTemplate,
            Cursor = Cursors.Hand,
            Focusable = true,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
        };
        AutomationProperties.SetAutomationId(btn, id);
        AutomationProperties.SetName(btn, name);
        SetLeft(btn, artX * _k);
        SetTop(btn, artY * _k);
        return btn;
    }

    private (ToggleButton Toggle, PixelBox Box) MakeToggle(string id, string label, int artX, int artY, Action onClick)
    {
        var box = new PixelBox(10, 10, _k, White, null, null, 0);
        var grid = new Grid { Width = 80 * _k, Height = 10 * _k };
        box.HorizontalAlignment = HorizontalAlignment.Left;
        box.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(box);
        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = MonoFont,
            FontSize = 14.0 * _k / 3.0,
            Foreground = TextDark,
            Margin = new Thickness(14 * _k, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });

        var toggle = new ToggleButton
        {
            Width = 80 * _k,
            Height = 10 * _k,
            Template = FlatToggleTemplate,
            Cursor = Cursors.Hand,
            Focusable = true,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Content = grid,
        };
        AutomationProperties.SetAutomationId(toggle, id);
        AutomationProperties.SetName(toggle, label);
        toggle.Click += (_, _) => onClick();
        SetLeft(toggle, artX * _k);
        SetTop(toggle, artY * _k);
        Children.Add(toggle);
        return (toggle, box);
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    private static ControlTemplate CreateFlatTemplate(Type targetType)
    {
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Stretch);
        // Without a painted background the mouse would fall through everything but the letters.
        var surface = new FrameworkElementFactory(typeof(Border));
        surface.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        surface.AppendChild(cp);
        return new ControlTemplate(targetType) { VisualTree = surface };
    }

    private static void DrawBox(DrawingContext dc, int x, int y, int w, int h, int k,
        SolidColorBrush fill, SolidColorBrush? shade, SolidColorBrush? hi, int cut)
    {
        void R(int rx, int ry, int rw, int rh, SolidColorBrush brush)
        {
            if (rw > 0 && rh > 0) dc.DrawRectangle(brush, null, new Rect(rx * k, ry * k, rw * k, rh * k));
        }

        R(x + cut, y, w - 2 * cut, h, Outline);
        R(x, y + cut, w, h - 2 * cut, Outline);
        R(x + 1, y + 1, w - 2, h - 2, fill);
        if (shade != null)
        {
            R(x + w - 2, y + 1, 1, h - 2, shade);
            R(x + 1, y + h - 2, w - 2, 1, shade);
        }
        if (hi != null) R(x + 1, y + 1, w - 3, 1, hi);
        if (cut > 0)
        {
            R(x + 1, y + 1, 1, 1, Outline);
            R(x + w - 2, y + 1, 1, 1, Outline);
            R(x + 1, y + h - 2, 1, 1, Outline);
            R(x + w - 2, y + h - 2, 1, 1, Outline);
        }
    }

    private static void DrawHeart(DrawingContext dc, int x, int y, int k)
    {
        for (int j = 0; j < HeartRows.Length; j++)
            for (int i = 0; i < HeartRows[j].Length; i++)
                if (HeartRows[j][i] == 'x')
                    dc.DrawRectangle(HeartPink, null, new Rect((x + i) * k, (y + j) * k, k, k));
    }

    private sealed class PixelBox : FrameworkElement
    {
        private readonly int _w;
        private readonly int _h;
        private readonly int _k;
        private readonly int _cut;
        private SolidColorBrush _fill;
        private SolidColorBrush? _shade;
        private SolidColorBrush? _hi;
        private bool _heart;

        public PixelBox(int w, int h, int k, SolidColorBrush fill, SolidColorBrush? shade, SolidColorBrush? hi, int cut)
        {
            _w = w;
            _h = h;
            _k = k;
            _fill = fill;
            _shade = shade;
            _hi = hi;
            _cut = cut;
            Width = w * k;
            Height = h * k;
            IsHitTestVisible = false;
        }

        public void SetHeart(bool on)
        {
            if (_heart == on) return;
            _heart = on;
            InvalidateVisual();
        }

        public void SetPalette(SolidColorBrush fill, SolidColorBrush? shade, SolidColorBrush? hi)
        {
            if (ReferenceEquals(_fill, fill) && ReferenceEquals(_shade, shade) && ReferenceEquals(_hi, hi)) return;
            _fill = fill;
            _shade = shade;
            _hi = hi;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            DrawBox(dc, 0, 0, _w, _h, _k, _fill, _shade, _hi, _cut);
            if (_heart) DrawHeart(dc, 2, 3, _k);
        }
    }

    private sealed class TileBox : FrameworkElement
    {
        private readonly string _spriteName;
        private readonly int _k;
        private bool _tet;
        private BitmapSource _bitmap = null!;
        private int _drawW;
        private int _drawH;
        private bool _highlighted;

        public TileBox(string spriteName, int k, bool tet = false)
        {
            _spriteName = spriteName;
            _k = k;
            _tet = tet;
            Width = 44 * k;
            Height = 45 * k;
            IsHitTestVisible = false;
            LoadSprite();
        }

        public void SetTet(bool tet)
        {
            if (_tet == tet) return;
            _tet = tet;
            LoadSprite();
            InvalidateVisual();
        }

        private void LoadSprite()
        {
            var sprite = PropSprite.Load(_spriteName, _tet);
            double maxW = 122.0 * _k / 3.0;
            double maxH = 80.0 * _k / 3.0;
            int maxScale = Math.Max(1, (int)Math.Round(2.0 * _k / 3.0, MidpointRounding.AwayFromZero));
            int kk = Math.Clamp(Math.Min((int)Math.Floor(maxW / sprite.W), (int)Math.Floor(maxH / sprite.H)), 1, maxScale);

            BitmapSource bmp = sprite.Bitmap;
            int srcW = sprite.W;
            if (srcW * kk > maxW)
            {
                srcW = Math.Clamp((int)Math.Floor(110.0 * _k / (3.0 * kk)), 1, sprite.W);
                var cropped = new CroppedBitmap(bmp, new Int32Rect(0, 0, srcW, sprite.H));
                cropped.Freeze();
                bmp = cropped;
            }
            _bitmap = bmp;
            _drawW = srcW * kk;
            _drawH = sprite.H * kk;
        }

        public void SetHighlighted(bool on)
        {
            if (_highlighted == on) return;
            _highlighted = on;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            DrawBox(dc, 0, 0, 44, 45, _k, _highlighted ? TileHi : White, Shade, null, 1);
            dc.PushClip(new RectangleGeometry(new Rect(_k, _k, 42 * _k, 43 * _k)));
            dc.DrawImage(_bitmap, new Rect(22 * _k - _drawW / 2, 19 * _k - _drawH / 2, _drawW, _drawH));
            dc.Pop();
        }
    }
}

internal sealed class DecorateWindow : Window
{
    private readonly DecoratePanel _panel;
    private readonly ScaleTransform _scale;
    private readonly int _k;
    private readonly int _initX;
    private readonly int _initY;

    public DecorateWindow(IDecorateHost host)
    {
        var (workLeft, workTop, workW, workH, dpi) = ReadWorkArea();
        _k = DecoratePanel.PixelSize(workW, workH, dpi);

        _panel = new DecoratePanel(host, _k);
        _scale = new ScaleTransform(1.0 / dpi, 1.0 / dpi);
        _panel.LayoutTransform = _scale;
        _panel.CloseRequested += Close;

        Title = "Decorate Miri's house";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = false;
        ShowInTaskbar = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        MinWidth = 0;
        MinHeight = 0;
        Content = _panel;

        int physW = 300 * _k;
        int physH = 238 * _k;
        _initX = workLeft + (workW - physW) / 2;
        _initY = workTop + (workH - physH) / 2;
        Left = _initX / dpi;
        Top = _initY / dpi;
        Width = physW / dpi;
        Height = physH / dpi;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowPos(hwnd, IntPtr.Zero, _initX, _initY, 300 * _k, 238 * _k, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        double dpi = newDpi.DpiScaleX > 0 ? newDpi.DpiScaleX : 1.0;
        _scale.ScaleX = _scale.ScaleY = 1.0 / dpi;
        Width = 300.0 * _k / dpi;
        Height = 238.0 * _k / dpi;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 300 * _k, 238 * _k, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _panel.Detach();
        base.OnClosed(e);
    }

    private (int Left, int Top, int W, int H, double Dpi) ReadWorkArea()
    {
        IntPtr hMon = MonitorFromPoint(new POINT(0, 0), MonitorDefaultToPrimary);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        double dpi = 1.0;

        if (hMon != IntPtr.Zero)
        {
            if (GetDpiForMonitor(hMon, MdtEffectiveDpi, out uint dx, out _) == 0 && dx > 0)
                dpi = dx / 96.0;
            if (GetMonitorInfo(hMon, ref mi))
                return (mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top, dpi);
        }

        try
        {
            var vd = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (vd > 0) dpi = vd;
        }
        catch { }

        return (0, 0, (int)Math.Round(SystemParameters.WorkArea.Width * dpi), (int)Math.Round(SystemParameters.WorkArea.Height * dpi), dpi);
    }

    private const uint MonitorDefaultToPrimary = 1;
    private const int MdtEffectiveDpi = 0;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT(int x, int y) { public int X = x, Y = y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}
