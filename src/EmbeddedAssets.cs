using System.Security.Cryptography;

namespace DeepSeekHarness.Gui;

internal static class EmbeddedAssets
{
    public static byte[] Read(string name)
    {
        using Stream stream = typeof(EmbeddedAssets).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"缺少内置资源：{name}。");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static string ExtractIcon(string name)
    {
        byte[] content = Read(name);
        string hash = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "deepseek-harness-gui", "assets");
        string path = Path.Combine(directory, hash + "-" + name);
        WriteIfDifferent(path, content);
        return path;
    }

    public static void WriteIfDifferent(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(content)) return;

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
