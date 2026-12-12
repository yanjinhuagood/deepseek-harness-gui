using Wivaryn;

namespace DeepSeekHarness.Gui;

internal sealed class WindowChrome : IDisposable
{
    private readonly BrowserView browser;
    private readonly string script;
    private string token = "";

    public WindowChrome(BrowserView browser)
    {
        this.browser = browser;
        using Stream stream = typeof(WindowChrome).Assembly.GetManifestResourceStream("WindowChrome.js")
            ?? throw new InvalidOperationException("缺少窗口标题栏脚本。");
        using var reader = new StreamReader(stream);
        script = reader.ReadToEnd();
        browser.NavigationCompleted += OnNavigation;
        browser.MessageReceived += OnMessage;
        browser.WindowStateChanged += OnWindowStateChanged;
    }

    private void OnNavigation(object? sender, string url)
    {
        token = Guid.NewGuid().ToString("N");
        browser.ExecuteJavaScript($"({script})('{token}');");
        SendWindowState();
    }

    private void OnMessage(object? sender, string message)
    {
        string prefix = $"dsh-window:{token}:";
        if (token.Length == 0 || !message.StartsWith(prefix, StringComparison.Ordinal)) return;
        switch (message[prefix.Length..])
        {
            case "minimize": browser.Minimize(); break;
            case "maximize":
                if (browser.WindowState == BrowserWindowState.Maximized) browser.Restore();
                else browser.Maximize();
                break;
            case "close": browser.Close(); break;
            case "drag": browser.BeginDrag(); break;
            case "system-menu": browser.ShowSystemMenu(); break;
            case "resize-left": browser.BeginResize(BrowserResizeEdge.Left); break;
            case "resize-right": browser.BeginResize(BrowserResizeEdge.Right); break;
            case "resize-top": browser.BeginResize(BrowserResizeEdge.Top); break;
            case "resize-bottom": browser.BeginResize(BrowserResizeEdge.Bottom); break;
            case "resize-top-left": browser.BeginResize(BrowserResizeEdge.TopLeft); break;
            case "resize-top-right": browser.BeginResize(BrowserResizeEdge.TopRight); break;
            case "resize-bottom-left": browser.BeginResize(BrowserResizeEdge.BottomLeft); break;
            case "resize-bottom-right": browser.BeginResize(BrowserResizeEdge.BottomRight); break;
        }
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => SendWindowState();

    private void SendWindowState()
    {
        if (token.Length == 0 || !browser.IsOpen) return;
        string maximized = browser.WindowState == BrowserWindowState.Maximized ? "true" : "false";
        browser.ExecuteJavaScript($"window.__dshWindowChromeState?.({maximized});");
    }

    public void Dispose()
    {
        browser.NavigationCompleted -= OnNavigation;
        browser.MessageReceived -= OnMessage;
        browser.WindowStateChanged -= OnWindowStateChanged;
    }
}
