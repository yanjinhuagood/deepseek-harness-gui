using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using Wivaryn;

namespace DeepSeekHarness.Gui;

internal static class Program
{
    private static BrowserOptions CreateBrowserOptions(string userDataDirectory)
    {
        if (OperatingSystem.IsLinux())
        {
            return new BrowserOptions
            {
                Title = "DeepSeek Harness",
                Width = 1280,
                Height = 860,
                OpenExternalLinksInBrowser = false,
                UserDataDirectory = userDataDirectory,
                LinuxApplicationId = "io.deepseek.harness.gui"
            };
        }

        return new BrowserOptions
        {
            Title = "DeepSeek Harness",
            Width = 1280,
            Height = 860,
            CenterOnCursorScreen = true,
            UseCustomTitleBar = true,
            OpenExternalLinksInBrowser = false,
            UserDataDirectory = userDataDirectory
        };
    }

    [STAThread]
    private static int Main()
    {
        try
        {
            using var server = new HarnessServer(AppContext.BaseDirectory);
            string userDataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "deepseek-harness-gui", "WebView2");
            using var browser = new BrowserView(CreateBrowserOptions(userDataDirectory));
            string iconFileName = OperatingSystem.IsWindows() ? "logo.ico" : "logo.png";
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
            {
                string icon = EmbeddedAssets.ExtractIcon(iconFileName);
                browser.SetWindowIcon(icon);
            }
            using var windowChrome = new WindowChrome(browser);
            using var loginPopup = new LoginPopup(browser, userDataDirectory);
            using var cancellation = new CancellationTokenSource();
            browser.Closed += (_, _) => cancellation.Cancel();
            InstallerProgress? latestProgress = null;
            bool progressPageReady = false;
            browser.NavigationCompleted += (_, _) =>
            {
                progressPageReady = true;
                if (latestProgress is not null)
                    UpdateInstallerProgress(browser, latestProgress);
            };
            Task ReportProgress(InstallerProgress progress)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                return browser.InvokeAsync(() =>
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    latestProgress = progress.DownloadedBytes is null && latestProgress?.DownloadedBytes is not null
                        ? progress with { DownloadedBytes = latestProgress.DownloadedBytes, TotalBytes = latestProgress.TotalBytes }
                        : progress;
                    if (progressPageReady)
                        UpdateInstallerProgress(browser, latestProgress);
                }, cancellation.Token);
            }
            browser.Error += (_, error) =>
            {
                // WebView2 reports cancellations when a navigation is superseded.
                if (error != "Navigation failed (WebView2 status 14).")
                    throw new InvalidOperationException(error);
            };
            browser.NavigateToHtml(Page("正在启动 DeepSeek Harness", "正在启动本地服务，请稍候。", isLoading: true));
            Task startup = StartAsync(browser, loginPopup, server, ReportProgress, cancellation.Token);
            browser.Run();
            cancellation.Cancel();
            server.Stop();
            try
            {
                startup.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            catch (InvalidOperationException) when (cancellation.IsCancellationRequested)
            {
                // Closing the native window faults queued UI work before Closed is dispatched.
            }
            return 0;
        }
        catch (Exception exception)
        {
            NativeMessageBox.Show("DeepSeek Harness 启动失败", exception.Message);
            return 1;
        }
    }

    private static async Task StartAsync(
        BrowserView browser,
        LoginPopup loginPopup,
        HarnessServer server,
        Func<InstallerProgress, Task> reportProgress,
        CancellationToken cancellation)
    {
        try
        {
            Uri url = await server.StartAsync(reportProgress, cancellation);
            await reportProgress(new("准备进入主界面。", Stage: InstallerStage.Ready));
            await browser.InvokeAsync(() =>
            {
                loginPopup.SetOrigin(url);
                browser.Navigate(url.AbsoluteUri);
            }, cancellation);
            int exitCode = await server.WaitForExitAsync(cancellation);
            await browser.InvokeAsync(() => browser.NavigateToHtml(Page(
                "DeepSeek Harness 已退出", $"服务进程已退出（退出码 {exitCode}）。请关闭窗口后重试。")), cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            server.Stop();
        }
        catch (InvalidOperationException) when (cancellation.IsCancellationRequested)
        {
            server.Stop();
        }
        catch (Exception exception)
        {
            server.Stop();
            try
            {
                await browser.InvokeAsync(() => browser.NavigateToHtml(Page("启动失败", exception.Message)), cancellation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            catch (InvalidOperationException) when (cancellation.IsCancellationRequested)
            {
            }
        }
    }

    private static void UpdateInstallerProgress(BrowserView browser, InstallerProgress progress)
    {
        string message = JavaScriptEncoder.Default.Encode(progress.Message);
        string downloadedBytes = progress.DownloadedBytes?.ToString(CultureInfo.InvariantCulture) ?? "null";
        string totalBytes = progress.TotalBytes?.ToString(CultureInfo.InvariantCulture) ?? "null";
        string update = $"{{message:\"{message}\",downloadedBytes:{downloadedBytes},totalBytes:{totalBytes},stage:{(int)progress.Stage}}}";
        browser.ExecuteJavaScript($"window.__dshUpdateProgress?.({update});");
    }

    private static string ProgressScript()
    {
        using Stream stream = typeof(Program).Assembly.GetManifestResourceStream("InstallerProgress.js")
            ?? throw new InvalidOperationException("缺少安装进度脚本。");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Page(string title, string message, bool isLoading = false) => $$"""
        <!doctype html><html lang="zh-CN"><head><meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1">
        <style>body{font:12px "Microsoft YaHei UI",sans-serif;background:#f6f7fb;color:#202633;display:grid;place-items:center;min-height:100vh;margin:0}
        main{box-sizing:border-box;width:min(420px,calc(100% - 32px));margin:16px;padding:22px;background:white;border-radius:12px;box-shadow:0 12px 40px #17223b18}
        h1{font-size:15px;font-weight:600;margin:0 0 10px} #status{font-size:12px;line-height:1.7;color:#596273;margin:0;white-space:pre-wrap;overflow-wrap:anywhere}
        .label,#download-details,#stage-details{font-size:11px;color:#596273;line-height:1.6;margin:6px 0 0;font-variant-numeric:tabular-nums}
        .label{margin-top:16px;color:#202633}
        .loading{height:3px;margin-top:7px;border-radius:4px;background:#e6eaf5;overflow:hidden}
        .loading::after{content:"";display:block;width:35%;height:100%;border-radius:inherit;background:#5276e8;animation:loading 1.4s ease-in-out infinite}
        .loading.determinate::after{width:var(--progress);animation:none;transform:none}
        .stages{display:grid;grid-template-columns:repeat(4,1fr);gap:4px;padding:0;margin:7px 0 0;list-style:none}
        .stages li{height:3px;border-radius:4px;background:#e6eaf5}
        .stages li[data-complete]{background:#5276e8}
        .stages li[data-current]{background:#afbfef}
        @keyframes loading{from{transform:translateX(-100%)}to{transform:translateX(286%)} }
        @media (prefers-reduced-motion:reduce){.loading::after{animation:none;transform:translateX(93%)} }</style></head>
        <body><main><h1>{{WebUtility.HtmlEncode(title)}}</h1><p id="status">{{WebUtility.HtmlEncode(message)}}</p>
        {{(isLoading ? """
        <div id="startup-progress" class="loading" role="progressbar" aria-label="正在启动服务"></div>
        <section id="installation-progress" hidden>
        <p class="label">Node.js 下载</p>
        <div id="progress" class="loading determinate" style="--progress:0%" role="progressbar" aria-label="Node.js 下载进度" aria-valuenow="0"></div>
        <p id="download-details">等待下载</p>
        <p class="label">安装总进度（按阶段）</p>
        <ol id="stages" class="stages" role="progressbar" aria-label="已完成安装阶段" aria-valuemin="0" aria-valuemax="4" aria-valuenow="0">
        <li title="下载 Node.js"></li><li title="校验并解压"></li><li title="安装 Harness"></li><li title="启动服务"></li></ol>
        <p id="stage-details">准备安装 · 已完成 0/4 阶段</p>
        </section>
        """ : "")}}
        {{(isLoading ? $"<script>{ProgressScript()}</script>" : "")}}</main></body></html>
        """;
}

internal sealed class HarnessServer : IDisposable
{
    private readonly string root;
    private readonly StringBuilder errors = new();
    private readonly object processLock = new();
    private Process? process;
    private bool started;

    public HarnessServer(string root) => this.root = root;

    public async Task<Uri> StartAsync(Func<InstallerProgress, Task> reportProgress, CancellationToken cancellation)
    {
        string runtime = await RuntimeInstaller.EnsureAsync(root, reportProgress, cancellation);
        await reportProgress(new("正在启动 DeepSeek Harness 服务。", Stage: InstallerStage.StartingHarness));
        string node = Path.Combine(runtime, "node", "node.exe");
        string cli = Path.Combine(runtime, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js");

        var start = new ProcessStartInfo(node)
        {
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in new[] { cli, "web", "--no-open", "--host", "127.0.0.1", "--port", "0" })
            start.ArgumentList.Add(arg);
        start.Environment["PATH"] = string.Join(Path.PathSeparator,
            Path.Combine(runtime, "node"),
            Path.Combine(runtime, "node_modules", ".bin"),
            start.Environment["PATH"]);

        var ready = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) =>
        {
            const string prefix = "dsh web: ";
            if (e.Data is not null && e.Data.StartsWith(prefix, StringComparison.Ordinal))
            {
                string text = e.Data[prefix.Length..].Trim();
                if (Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) &&
                    uri.Scheme == Uri.UriSchemeHttp && uri.Host == "127.0.0.1" &&
                    uri.Port > 0 && string.IsNullOrEmpty(uri.UserInfo))
                    ready.TrySetResult(uri);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (errors)
            {
                if (errors.Length < 8192) errors.AppendLine(e.Data);
            }
        };
        if (!process.Start()) throw new InvalidOperationException("无法启动内置 dsh。");
        started = true;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        Task exited = process.WaitForExitAsync(cancellation);
        Task timeout = Task.Delay(TimeSpan.FromMinutes(2), cancellation);
        Task completed = await Task.WhenAny(ready.Task, exited, timeout);
        cancellation.ThrowIfCancellationRequested();
        if (completed == ready.Task) return await ready.Task;
        if (completed == exited)
        {
            process.WaitForExit();
            string detail;
            lock (errors) detail = errors.ToString().Trim();
            throw new InvalidOperationException($"dsh 启动失败（退出码 {process.ExitCode}）。\n{detail}");
        }
        throw new TimeoutException("dsh 启动超时。请检查现有 web 配置是否允许输出本地启动地址。");
    }

    public async Task<int> WaitForExitAsync(CancellationToken cancellation)
    {
        Process child = process ?? throw new InvalidOperationException("dsh 尚未启动。");
        await child.WaitForExitAsync(cancellation);
        return child.ExitCode;
    }

    public void Stop()
    {
        lock (processLock)
        {
            if (process is null || !started) return;
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }
                process.WaitForExit();
            }
        }
    }

    public void Dispose()
    {
        Stop();
        process?.Dispose();
    }
}
