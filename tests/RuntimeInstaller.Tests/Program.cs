using System.Security.Cryptography;
using System.Text;
using DeepSeekHarness.Gui;

string root = Path.Combine(Path.GetTempPath(), "dsh-installer-test-" + Guid.NewGuid().ToString("N"));
string lockContents = Guid.NewGuid().ToString("N");
string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lockContents))).ToLowerInvariant();
string cacheRoot = Path.Combine(root, "cache");
string cache = Path.Combine(cacheRoot, "v24.14.0-" + hash);
Directory.CreateDirectory(Path.Combine(root, "runtime"));
try
{
    Assert(EmbeddedAssets.Read("runtime.package.json").Length > 0 &&
        EmbeddedAssets.Read("runtime.package-lock.json").Length > 0,
        "The runtime manifests should be embedded.");
    string bundled = Path.Combine(root, "runtime");
    File.WriteAllText(Path.Combine(bundled, "package.json"), "{}");
    File.WriteAllText(Path.Combine(bundled, "package-lock.json"), lockContents);

    CreateRuntime(bundled);
    string result = await RuntimeInstaller.EnsureAsync(root, UnexpectedProgress, CancellationToken.None);
    Assert(result == bundled, "A complete bundled runtime should be reused.");

    File.Delete(Path.Combine(bundled, "node", "node.exe"));
    CreateRuntime(cache);
    result = await RuntimeInstaller.EnsureCachedAsync(cacheRoot, Encoding.UTF8.GetBytes("{}"),
        Encoding.UTF8.GetBytes(lockContents), UnexpectedProgress, CancellationToken.None);
    Assert(result == cache, "A complete cached runtime should be reused.");
    Assert(File.ReadAllBytes(Path.Combine(cache, "dsh.cmd")).SequenceEqual(EmbeddedAssets.Read("dsh.cmd")),
        "The cached runtime should contain the embedded command launcher.");
    File.WriteAllText(Path.Combine(cache, "dsh.cmd"), "old launcher");
    await RuntimeInstaller.EnsureCachedAsync(cacheRoot, Encoding.UTF8.GetBytes("{}"),
        Encoding.UTF8.GetBytes(lockContents), UnexpectedProgress, CancellationToken.None);
    Assert(File.ReadAllBytes(Path.Combine(cache, "dsh.cmd")).SequenceEqual(EmbeddedAssets.Read("dsh.cmd")),
        "An outdated command launcher should be updated.");
    await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RuntimeInstaller.EnsureCachedAsync(
        cacheRoot, Encoding.UTF8.GetBytes("{}"), Encoding.UTF8.GetBytes(lockContents),
        UnexpectedProgress, CancellationToken.None)));
    Assert(File.ReadAllBytes(Path.Combine(cache, "dsh.cmd")).SequenceEqual(EmbeddedAssets.Read("dsh.cmd")),
        "Concurrent cache reuse should leave a valid launcher.");

    Directory.Delete(cache, recursive: true);
    using var cancellation = new CancellationTokenSource();
    cancellation.Cancel();
    try
    {
        await RuntimeInstaller.EnsureCachedAsync(cacheRoot, Encoding.UTF8.GetBytes("{}"),
            Encoding.UTF8.GetBytes(lockContents), _ => Task.CompletedTask, cancellation.Token);
        throw new InvalidOperationException("Cancelled installation did not stop.");
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
    {
        Assert(!Directory.Exists(cache), "Cancelled installation must not create a completed cache.");
    }
    Console.WriteLine("Runtime installer tests passed.");
}
finally
{
    if (Directory.Exists(cache)) Directory.Delete(cache, recursive: true);
    if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
}

static void CreateRuntime(string runtime)
{
    string node = Path.Combine(runtime, "node", "node.exe");
    string cli = Path.Combine(runtime, "node_modules", "@deepseek-ai", "dsh", "lib", "bin.js");
    Directory.CreateDirectory(Path.GetDirectoryName(node)!);
    Directory.CreateDirectory(Path.GetDirectoryName(cli)!);
    File.WriteAllText(node, "");
    File.WriteAllText(cli, "");
}

static Task UnexpectedProgress(InstallerProgress _) => throw new InvalidOperationException("Unexpected installation.");
static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
