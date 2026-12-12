using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace DeepSeekHarness.Gui;

internal static class RuntimeInstaller
{
    private const string NodeVersion = "v24.14.0";
    private const string ArchiveName = "node-v24.14.0-win-x64.zip";
    private const string NodeUrl = "https://nodejs.org/dist/v24.14.0/";

    public static async Task<string> EnsureAsync(string root, Func<InstallerProgress, Task> reportProgress, CancellationToken cancellation)
    {
        string bundled = Path.Combine(root, "runtime");
        if (IsComplete(bundled)) return bundled;

        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "deepseek-harness-gui", "runtime");
        return await EnsureCachedAsync(cache, EmbeddedAssets.Read("runtime.package.json"),
            EmbeddedAssets.Read("runtime.package-lock.json"), reportProgress, cancellation);
    }

    internal static async Task<string> EnsureCachedAsync(string cache, byte[] manifest, byte[] lockFile,
        Func<InstallerProgress, Task> reportProgress, CancellationToken cancellation)
    {
        string hash = Convert.ToHexString(SHA256.HashData(lockFile)).ToLowerInvariant();
        string runtime = Path.Combine(cache, $"{NodeVersion}-{hash}");
        Directory.CreateDirectory(cache);
        if (IsComplete(runtime))
        {
            EmbeddedAssets.WriteIfDifferent(Path.Combine(runtime, "dsh.cmd"), EmbeddedAssets.Read("dsh.cmd"));
            return runtime;
        }

        await reportProgress(new("首次使用需要下载 Node.js 和 DeepSeek Harness，请保持网络连接。"));
        using FileStream installLock = await AcquireLockAsync(Path.Combine(cache, "install.lock"), cancellation);
        if (IsComplete(runtime))
        {
            EmbeddedAssets.WriteIfDifferent(Path.Combine(runtime, "dsh.cmd"), EmbeddedAssets.Read("dsh.cmd"));
            return runtime;
        }

        string staging = Path.Combine(cache, ".install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            await reportProgress(new("正在检查 Node.js 下载文件。", Stage: InstallerStage.DownloadingNode));
            string checksums = await client.GetStringAsync(NodeUrl + "SHASUMS256.txt", cancellation);
            string[] matches = checksums.Split('\n')
                .Select(line => line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length == 2 && parts[1].TrimStart('*') == ArchiveName)
                .Select(parts => parts[0])
                .ToArray();
            if (matches.Length != 1 || matches[0].Length != 64)
                throw new InvalidDataException("未找到 Node.js 下载文件的 SHA-256 校验值。");

            string archive = Path.Combine(staging, ArchiveName);
            using (HttpResponseMessage response = await client.GetAsync(NodeUrl + ArchiveName, HttpCompletionOption.ResponseHeadersRead, cancellation))
            {
                response.EnsureSuccessStatusCode();
                long? totalBytes = response.Content.Headers.ContentLength;
                await using Stream input = await response.Content.ReadAsStreamAsync(cancellation);
                await using FileStream output = File.Create(archive);
                byte[] buffer = new byte[81920];
                long downloadedBytes = 0;
                long lastReportedAt = 0;
                var stopwatch = Stopwatch.StartNew();
                await reportProgress(new("正在下载 Node.js 绿色版。", 0, totalBytes, InstallerStage.DownloadingNode));
                int bytesRead;
                while ((bytesRead = await input.ReadAsync(buffer, cancellation)) != 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, bytesRead), cancellation);
                    downloadedBytes += bytesRead;
                    if (stopwatch.ElapsedMilliseconds - lastReportedAt >= 150)
                    {
                        await reportProgress(new("正在下载 Node.js 绿色版。", downloadedBytes, totalBytes, InstallerStage.DownloadingNode));
                        lastReportedAt = stopwatch.ElapsedMilliseconds;
                    }
                }
                await reportProgress(new("Node.js 下载完成。", downloadedBytes, downloadedBytes, InstallerStage.PreparingNode));
            }
            await reportProgress(new("正在校验 Node.js 文件。", Stage: InstallerStage.PreparingNode));
            await using (FileStream stream = File.OpenRead(archive))
            {
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellation));
                if (!actual.Equals(matches[0], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Node.js 下载文件的 SHA-256 校验失败。");
            }

            await reportProgress(new("正在解压 Node.js，请稍候。", Stage: InstallerStage.PreparingNode));
            ZipFile.ExtractToDirectory(archive, staging);
            File.Delete(archive);
            Directory.Move(Path.Combine(staging, "node-" + NodeVersion + "-win-x64"), Path.Combine(staging, "node"));
            File.WriteAllBytes(Path.Combine(staging, "package.json"), manifest);
            File.WriteAllBytes(Path.Combine(staging, "package-lock.json"), lockFile);
            File.WriteAllBytes(Path.Combine(staging, "dsh.cmd"), EmbeddedAssets.Read("dsh.cmd"));

            await reportProgress(new("正在安装 DeepSeek Harness，请稍候。", Stage: InstallerStage.InstallingHarness));
            await InstallDependenciesAsync(staging, cancellation);
            if (!IsComplete(staging))
                throw new InvalidDataException("DeepSeek Harness 安装不完整，请检查网络后重试。");

            if (Directory.Exists(runtime))
                Directory.Delete(runtime, recursive: true);
            Directory.Move(staging, runtime);
            return runtime;
        }

        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    private static bool IsComplete(string runtime) =>
        File.Exists(Path.Combine(runtime, "node", "node.exe")) &&
        File.Exists(Path.Combine(runtime, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js"));

    private static async Task<FileStream> AcquireLockAsync(string path, CancellationToken cancellation)
    {
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception) when ((exception.HResult & 0xFFFF) == 32)
            {
                await Task.Delay(500, cancellation);
            }
        }

    }

    private static async Task InstallDependenciesAsync(string staging, CancellationToken cancellation)
    {
        string nodeDirectory = Path.Combine(staging, "node");
        var start = new ProcessStartInfo(Path.Combine(nodeDirectory, "node.exe"))
        {
            WorkingDirectory = staging,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in new[] {
            Path.Combine(nodeDirectory, "node_modules", "npm", "bin", "npm-cli.js"),
            "ci", "--omit=dev", "--no-audit", "--no-fund"
        })
            start.ArgumentList.Add(argument);
        start.Environment["PATH"] = string.Join(Path.PathSeparator, nodeDirectory, start.Environment["PATH"]);

        var output = new StringBuilder();
        using var process = new Process { StartInfo = start };
        void Capture(object? _, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            lock (output)
            {
                if (output.Length < 16384) output.AppendLine(e.Data);
            }

        }
        process.OutputDataReceived += Capture;
        process.ErrorDataReceived += Capture;
        cancellation.ThrowIfCancellationRequested();
        if (!process.Start()) throw new InvalidOperationException("无法启动 npm 安装 DeepSeek Harness。");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellation);
            process.WaitForExit();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            process.WaitForExit();
            throw;
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"DeepSeek Harness 安装失败（退出码 {process.ExitCode}）。\n{output}");
    }
}

internal enum InstallerStage
{
    Preparing,
    DownloadingNode,
    PreparingNode,
    InstallingHarness,
    StartingHarness,
    Ready
}

internal sealed record InstallerProgress(
    string Message,
    long? DownloadedBytes = null,
    long? TotalBytes = null,
    InstallerStage Stage = InstallerStage.Preparing);
