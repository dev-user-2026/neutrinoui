using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace NeutrinoUI;

public static class SnapshotHelper
{
    public static string CaptureTopLevel(TopLevel tl)
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        string file = Path.Combine(AppPaths.DataDirectory, "screenshot.png");
        Window? mainWin = tl as Window;
        if (mainWin?.Owner is Window ownerWin) mainWin = ownerWin;

        Visual rootVisual = (mainWin?.Content as Visual) ?? (tl.Content as Visual) ?? tl;
        int w = Math.Max(1, (int)Math.Round(rootVisual.Bounds.Width > 0 ? rootVisual.Bounds.Width : tl.ClientSize.Width));
        int h = Math.Max(1, (int)Math.Round(rootVisual.Bounds.Height > 0 ? rootVisual.Bounds.Height : tl.ClientSize.Height));

        using var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
        rtb.Render(rootVisual);
        if (mainWin != null)
            foreach (var owned in mainWin.OwnedWindows)
                if (owned.IsVisible && owned.Content is Visual ov) rtb.Render(ov);

        using var ms = new MemoryStream();
        rtb.Save(ms);
        File.WriteAllBytes(file, ms.ToArray());
        return file;
    }

    public static string SaveSnapshot(Visual root, Visual? overlay = null) =>
        TopLevel.GetTopLevel(root) is { } tl ? CaptureTopLevel(tl) : "";
}