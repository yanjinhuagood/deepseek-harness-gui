using System.Runtime.InteropServices;

namespace DeepSeekHarness.Gui;

internal static class NativeMessageBox
{
    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint window, string text, string caption, uint type);

    public static void Show(string caption, string text) => MessageBox(0, text, caption, 0x10);
}
