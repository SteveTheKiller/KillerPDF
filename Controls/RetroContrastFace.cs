using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Accessibility;

namespace KillerPDF.Controls;

/// <summary>98SE draws the live page and its open tab in RetroDocumentFaceBrush, a gray of KillerPDF's own that the
/// kit's contrast colors don't replace. Under a Windows contrast theme a pane takes the contrast page color there
/// instead, as every other surface does, and its own gray comes back when the contrast theme turns off.</summary>
internal static class RetroContrastFace
{
    private const string FaceKey = "RetroDocumentFaceBrush";

    /// <summary>The colors only KillerPDF has that take a Windows contrast color as they are: the name of a chosen radio
    /// button or ticked box. Call it before the first theme is applied.</summary>
    internal static void AddNames() => HighContrastResources.Add(ContrastColor.WindowText, "RadioAccentText");

    // The kit marks the window before it swaps the colors in, so this waits for the swap and still lands before the
    // next frame is drawn.
    internal static void Follow(FrameworkElement pane) =>
        pane.Dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
        {
            if (HighContrastResources.GetIsActive(pane) && pane.TryFindResource("ContentPaneBrush") is Brush page)
                pane.Resources[FaceKey] = page;
            else
                pane.Resources.Remove(FaceKey);
        });
}
