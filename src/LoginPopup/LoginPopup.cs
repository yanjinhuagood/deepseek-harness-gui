using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Text.Json;
using Wivaryn;

namespace DeepSeekHarness.Gui;

internal sealed class LoginPopup : IDisposable
{
    private readonly BrowserView main;
    private readonly string userDataDirectory;
    private readonly HashSet<BrowserView> windows = [];
    private BrowserView? current;
    private Guid currentId;
    private Uri? origin;

    public LoginPopup(BrowserView main, string userDataDirectory)
    {
        this.main = main;
        this.userDataDirectory = userDataDirectory;
        main.NavigationCompleted += OnMainNavigation;
        main.MessageReceived += OnMessage;
    }

    public void SetOrigin(Uri url) => origin = new Uri(url.GetLeftPart(UriPartial.Authority));

    private void OnMainNavigation(object? sender, string url)
    {
        current?.Close();
        if (origin is null || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            uri.GetLeftPart(UriPartial.Authority) != origin.GetLeftPart(UriPartial.Authority))
            return;
        using Stream stream = typeof(LoginPopup).Assembly.GetManifestResourceStream("LoginPopupScript.js")
            ?? throw new InvalidOperationException("缺少登录窗口脚本。");
        using var reader = new StreamReader(stream);
        main.ExecuteJavaScript(reader.ReadToEnd());
    }

    private void OnMessage(object? sender, string message)
    {
        using JsonDocument document = ParseMessage(message);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("kind", out JsonElement kind) || kind.ValueKind != JsonValueKind.String ||
            kind.GetString() != "dsh-login-popup" ||
            !root.TryGetProperty("action", out JsonElement action) || action.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("id", out JsonElement idValue) || idValue.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(idValue.GetString(), out Guid id))
            return;

        if (action.GetString() == "close")
        {
            if (id == currentId) current?.Close();
            return;
        }
        if (action.GetString() == "bounds")
        {
            if (id == currentId && current is not null && TryReadBounds(root, out Bounds bounds))
                Position(current, bounds);
            return;
        }
        if (action.GetString() != "open" ||
            !root.TryGetProperty("url", out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            !Uri.TryCreate(value.GetString(), UriKind.Absolute, out Uri? url) ||
            url.Scheme != Uri.UriSchemeHttps || url.Host != "platform.deepseek.com" ||
            !url.IsDefaultPort || !string.IsNullOrEmpty(url.UserInfo) || url.AbsolutePath != "/dsh/authorize" ||
            !TryReadBounds(root, out Bounds initialBounds))
            return;

        current?.Close();
        var popup = BrowserView.CreateEmbedded(main.NativeHandle, new BrowserOptions
        {
            Title = "DeepSeek 开放平台登录",
            Width = 900,
            Height = 750,
            OpenExternalLinksInBrowser = false,
            UserDataDirectory = userDataDirectory
        });
        windows.Add(popup);
        current = popup;
        currentId = id;
        Position(popup, initialBounds);
        popup.Error += (_, error) =>
        {
            if (error != "Navigation failed (WebView2 status 14).")
                NativeMessageBox.Show("登录页面错误", error);
        };
        popup.NavigationCompleted += (_, address) =>
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? destination)) return;
            if (destination.Scheme == Uri.UriSchemeHttps && destination.Host == "platform.deepseek.com" &&
                destination.IsDefaultPort && destination.AbsolutePath == "/dsh/authorized")
            {
                popup.Close();
                return;
            }
            if (main.IsOpen && current == popup)
            {
                string displayedOrigin = destination.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
                string escapedOrigin = JsonEncodedText.Encode(displayedOrigin).ToString();
                main.ExecuteJavaScript($"window.__dshLoginPopupAddress?.('{id:D}',\"{escapedOrigin}\")");
            }
        };
        popup.Closed += (_, _) =>
        {
            if (current == popup)
            {
                current = null;
                if (main.IsOpen)
                    main.ExecuteJavaScript($"window.__dshLoginPopupClosed?.('{id:D}')");
            }
            windows.Remove(popup);
            popup.Dispose();
        };
        popup.Navigate(url.AbsoluteUri);
    }

    private static JsonDocument ParseMessage(string message)
    {
        try { return JsonDocument.Parse(message); }
        catch (JsonException) { return JsonDocument.Parse("null"); }
    }

    private readonly record struct Bounds(double X, double Y, double Width, double Height,
        double ViewportWidth, double ViewportHeight);

    private static bool TryReadBounds(JsonElement root, out Bounds bounds)
    {
        bounds = default;
        if (!root.TryGetProperty("bounds", out JsonElement data) || data.ValueKind != JsonValueKind.Object ||
            !ReadNumber(data, "x", out double x) || !ReadNumber(data, "y", out double y) ||
            !ReadNumber(data, "width", out double width) || !ReadNumber(data, "height", out double height) ||
            !ReadNumber(data, "viewportWidth", out double viewportWidth) ||
            !ReadNumber(data, "viewportHeight", out double viewportHeight) ||
            viewportWidth <= 0 || viewportHeight <= 0 || width < 0 || height < 0 ||
            x < 0 || y < 0 || x + width > viewportWidth + 1 || y + height > viewportHeight + 1)
            return false;
        bounds = new Bounds(x, y, width, height, viewportWidth, viewportHeight);
        return true;
    }

    private static bool ReadNumber(JsonElement data, string name, out double value)
    {
        value = 0;
        return data.TryGetProperty(name, out JsonElement number) && number.ValueKind == JsonValueKind.Number &&
            number.TryGetDouble(out value) && double.IsFinite(value);
    }

    private void Position(BrowserView popup, Bounds bounds)
    {
        if (!GetClientRect(main.NativeHandle, out Rect client))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "无法获取主窗口大小。");
        int clientWidth = client.Right - client.Left;
        int clientHeight = client.Bottom - client.Top;
        if (clientWidth <= 0 || clientHeight <= 0 || bounds.Width <= 0 || bounds.Height <= 0) return;
        double scaleX = clientWidth / bounds.ViewportWidth;
        double scaleY = clientHeight / bounds.ViewportHeight;
        int left = (int)Math.Round(bounds.X * scaleX);
        int top = (int)Math.Round(bounds.Y * scaleY);
        int right = (int)Math.Round((bounds.X + bounds.Width) * scaleX);
        int bottom = (int)Math.Round((bounds.Y + bounds.Height) * scaleY);
        if (!SetWindowPos(popup.NativeHandle, 0, left, top, right - left, bottom - top, 0x0010 | 0x0040))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "无法调整登录区域大小。");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out Rect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    public void Dispose()
    {
        main.NavigationCompleted -= OnMainNavigation;
        main.MessageReceived -= OnMessage;
        foreach (BrowserView window in windows) window.Dispose();
    }
}
