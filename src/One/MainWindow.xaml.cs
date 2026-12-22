using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using System.Windows.Controls;
using System.Windows.Documents;
using One.Core.Services;
using One.Platform;

namespace One;

/// <summary>
/// Hosts the web interface (src/One.Web, React + shadcn/ui) in WebView2.
/// The files are embedded in ONE.exe and served from https://one.app/.
/// </summary>
public partial class MainWindow : Window
{
    private const string Origin = "https://one.app/";
    private readonly Bridge _bridge;
    private bool _closed;

    public MainWindow()
    {
        InitializeComponent();
        _bridge = new Bridge(App.Current, this);
        ApplyTheme();
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
        StateChanged += (_, _) => UpdateMaximized();
        Loaded += async (_, _) => await InitWebAsync();
        // The hover list is only built when it is really looked at.
        UsagePill.ToolTipOpening += (_, _) => UsageTip.Content = _usage == null ? null : UsageTable(_usage);
        Closed += (_, _) =>
        {
            _closed = true;
            _bridge.Detach();
            Web.Dispose();
        };
    }

    public void AllowClose() => Close();

    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    /// <summary>Width of the lime "Active" bar on the right of the web UI (running-rail.tsx).</summary>
    private const double RailWidth = 68;

    /// <summary>The gradient reaches full lime where the right bar starts, so both meet without a seam.</summary>
    private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > RailWidth) LimeStop.Offset = (e.NewSize.Width - RailWidth) / e.NewSize.Width;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    /// <summary>
    /// A maximized window without the Windows frame reaches past the screen edges by the
    /// frame's width; this inset keeps the title bar and content on screen.
    /// </summary>
    private void UpdateMaximized()
    {
        var max = WindowState == WindowState.Maximized;
        MaxButton.Content = max ? "\uE923" : "\uE922";
        MaxButton.ToolTip = max ? "Restore" : "Maximize";
        Root.Margin = max ? Theme.MaximizedInset(this) : new Thickness(0);
        // Minimized: the page counts as hidden, so the animated background stops drawing.
        Web.Visibility = WindowState == WindowState.Minimized ? Visibility.Hidden : Visibility.Visible;
        App.Current.SetWindowVisible(WindowState != WindowState.Minimized);
    }

    // ---- CPU / RAM of the open sim racing apps (title bar) -------------------

    private static readonly Brush Paper = Frozen(0xf7, 0xf8, 0xf8);
    private static readonly Brush Fog = Frozen(0x8a, 0x8f, 0x98);
    private static readonly Brush Ash = Frozen(0x62, 0x66, 0x6d);
    private static readonly Brush Lime = Frozen(0xe4, 0xf2, 0x22);
    private static readonly Brush Line = Frozen(0x23, 0x25, 0x2a);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>Shows the total of the open apps in the title bar and every app in its hover list.</summary>
    public void ShowUsage(UsageReport report)
    {
        UsagePill.Visibility = Visibility.Visible;
        var apps = report.Apps.Count;
        UsageCount.Text = apps == 1 ? "1 app" : $"{apps} apps";
        UsageCpu.Text = apps == 0 ? "–" : report.Ready ? UsageMeter.FormatCpu(report.AppsCpuPercent) : "…";
        UsageRam.Text = apps == 0 ? "–" : UsageMeter.FormatMemory(report.AppsMemoryBytes);
        _usage = report;
        if (UsageTip.IsOpen) UsageTip.Content = UsageTable(report);
    }

    private UsageReport? _usage;

    private static UIElement UsageTable(UsageReport report)
    {
        var grid = new Grid { MinWidth = 260 };
        TextElement.SetFontFamily(grid, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        TextElement.SetFontSize(grid, 12);
        Typography.SetNumeralAlignment(grid, FontNumeralAlignment.Tabular);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        void Row(params UIElement[] cells)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < cells.Length; i++)
            {
                Grid.SetRow(cells[i], grid.RowDefinitions.Count - 1);
                Grid.SetColumn(cells[i], i);
                if (cells.Length == 1)
                {
                    Grid.SetColumnSpan(cells[i], 3);
                    if (cells[i] is TextBlock t) t.MaxWidth = double.PositiveInfinity;
                }
                grid.Children.Add(cells[i]);
            }
        }
        TextBlock Cell(string text, Brush color, bool right = false, bool bold = false, double top = 3) => new()
        {
            Text = text, Foreground = color, Margin = new Thickness(right ? 18 : 0, top, 0, 0),
            TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, MinWidth = right ? 52 : 0,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = right ? double.PositiveInfinity : 230,
        };
        string Cpu(UsageRow r) => report.Ready ? UsageMeter.FormatCpu(r.CpuPercent) : "…";
        void Rule() => Row(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 8, 0, 5) });

        Row(Cell("Sim racing apps", Fog, top: 0), Cell("CPU", Fog, true, top: 0), Cell("RAM", Fog, true, top: 0));
        Rule();
        if (report.Apps.Count == 0) Row(Cell("No sim racing apps open.", Ash));
        foreach (var r in report.Apps)
            Row(Cell(r.Name, Paper), Cell(Cpu(r), Paper, true), Cell(UsageMeter.FormatMemory(r.MemoryBytes), Paper, true));
        if (report.Apps.Count > 1)
        {
            Rule();
            Row(Cell("Total", Lime, bold: true, top: 0),
                Cell(report.Ready ? UsageMeter.FormatCpu(report.AppsCpuPercent) : "…", Lime, true, true, 0),
                Cell(UsageMeter.FormatMemory(report.AppsMemoryBytes), Lime, true, true, 0));
        }
        if (report.Sims.Count > 0)
        {
            Row(Cell("Sims (not in the total)", Fog, top: 14));
            Rule();
            foreach (var r in report.Sims)
                Row(Cell(r.Name, Paper), Cell(Cpu(r), Paper, true), Cell(UsageMeter.FormatMemory(r.MemoryBytes), Paper, true));
        }
        Row(Cell("CPU = share of the whole processor, RAM = private memory,", Ash, top: 12));
        Row(Cell("both like Task Manager. Updated every 2 seconds.", Ash, top: 0));
        return grid;
    }

    public void OnThemeChanged()
    {
        ApplyTheme();
        Theme.ApplyTitleBar(this);
    }

    private void ApplyTheme()
    {
        var c = Theme.Background;
        Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        Web.DefaultBackgroundColor = c;
    }

    private async Task InitWebAsync()
    {
        try
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ONE", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await Web.EnsureCoreWebView2Async(env);
        }
        catch (Exception) when (_closed)
        {
            return; // closed again before it was ready
        }
        catch (Exception e)
        {
            App.Current.AddLog("WebView2 is missing or does not start: " + e.Message);
            var answer = MessageBox.Show(this,
                "ONE's window needs the Microsoft Edge WebView2 Runtime. " +
                "It usually comes with Windows 11.\n\nOpen the download page now?",
                "ONE", MessageBoxButton.YesNo);
            if (answer == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("https://developer.microsoft.com/microsoft-edge/webview2/") { UseShellExecute = true });
            return;
        }

        if (_closed) return;
        var core = Web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = Debugger.IsAttached;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;

        core.AddWebResourceRequestedFilter(Origin + "*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += ServeEmbeddedFile;
        core.WebMessageReceived += (_, args) => _bridge.Handle(args.WebMessageAsJson);
        core.NavigationStarting += (_, args) =>
        {
            // Only our own pages inside the window; everything else goes to the normal browser.
            if (args.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;
            args.Cancel = true;
            OpenExternal(args.Uri);
        };
        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            OpenExternal(args.Uri);
        };
        core.ProcessFailed += OnWebProcessFailed;

        _bridge.Attach(json => core.PostWebMessageAsJson(json));
        core.NavigationCompleted += (_, _) => _bridge.PushNow();
        core.Navigate(Origin + "index.html");
    }

    private static DateTime _lastRecovery; // shared: a new window must not start over

    /// <summary>Brings the page back after a crash of the web view (e.g. a graphics driver reset) instead of leaving it blank.</summary>
    private void OnWebProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    {
        App.Current.AddLog("Window process crashed: " + args.ProcessFailedKind);
        if (args.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.BrowserProcessExited)) return;
        if (DateTime.UtcNow - _lastRecovery < TimeSpan.FromSeconds(30)) return; // crashes right away again: don't loop
        _lastRecovery = DateTime.UtcNow;
        var browserGone = args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited;
        // Not inside the event: WebView2 does not allow closing or reloading from its own handler.
        Dispatcher.BeginInvoke(() =>
        {
            if (_closed) return;
            if (!browserGone)
            {
                Web.CoreWebView2?.Reload();
                return;
            }
            // This web view can't be used again: open a new window, unless nobody was looking at this one.
            var minimized = WindowState == WindowState.Minimized;
            Close();
            if (!minimized) App.Current.ShowMainWindow();
        });
    }

    private static void OpenExternal(string uri)
    {
        if (uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    }

    private void ServeEmbeddedFile(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        var path = new Uri(args.Request.Uri).AbsolutePath.TrimStart('/');
        if (path.Length == 0) path = "index.html";
        if (path.StartsWith("logo/", StringComparison.Ordinal))
        {
            ServeLogo(args, Uri.UnescapeDataString(path["logo/".Length..]));
            return;
        }
        // Built on Windows the resource names use "\" between folders, elsewhere "/".
        var asm = Assembly.GetExecutingAssembly();
        var stream = asm.GetManifestResourceStream("ui/" + path) ?? asm.GetManifestResourceStream("ui/" + path.Replace('/', '\\'));
        var env = Web.CoreWebView2.Environment;
        if (stream == null)
        {
            args.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        var headers = $"Content-Type: {ContentType(path)}\r\nCache-Control: no-cache";
        args.Response = env.CreateWebResourceResponse(stream, 200, "OK", headers);
    }

    /// <summary>Logos found on the apps' websites, from %LocalAppData%\ONE\icons.</summary>
    private void ServeLogo(CoreWebView2WebResourceRequestedEventArgs args, string id)
    {
        var env = Web.CoreWebView2.Environment;
        var image = App.Current.WebIcons.Store.Read(id);
        if (image == null)
        {
            args.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        // No scripts or external loads inside SVG logos.
        var headers = $"Content-Type: {image.MimeType}\r\nCache-Control: max-age=86400\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'";
        args.Response = env.CreateWebResourceResponse(new MemoryStream(image.Data), 200, "OK", headers);
    }

    private static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".woff2" => "font/woff2",
        ".json" => "application/json",
        _ => "application/octet-stream",
    };
}
