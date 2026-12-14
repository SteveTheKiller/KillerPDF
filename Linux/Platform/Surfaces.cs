namespace KillerPDF.Shell
{
    /// <summary>What the viewer reads off the window's class itself.</summary>
    public sealed partial class MainWindow
    {
        internal const double ZoomMin = 0.05, ZoomMax = 5.0, ZoomStep = 0.15;
        /// <summary>The film grain a dialog takes from its window.</summary>
        internal IImage? GrainTextureSource => (this.TryFindResource("GrainBrushShared") as Avalonia.Media.IImageBrush)?.Source as IImage;
    }
}
