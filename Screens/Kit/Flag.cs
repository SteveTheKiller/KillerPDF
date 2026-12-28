using Avalonia.Controls;
using Avalonia.Layout;
using A = Avalonia;
using M = Avalonia.Media;

namespace KillerPDF.Screens
{
    /// <summary>The round flag of a language, the same one the Windows app has in its menu
    /// (Controls/LanguageFlags.cs, with the drawing types in InkCanvas.cs and WpfTypes.cs).</summary>
    internal sealed class Flag : Control
    {
        private readonly System.Windows.Media.DrawingGroup _picture;
        private readonly M.IPen _rim;

        internal Flag(Kit kit, string language, double size)
        {
            var badge = (System.Windows.Controls.Grid)Controls.LanguageFlags.Badge(Enum.Parse<Services.Locale>(language), size);
            _picture = badge.Children.OfType<System.Windows.Controls.Image>().Single().Source!.Picture;
            _rim = new M.Pen(kit.Veil(0.25));
            (Width, Height, VerticalAlignment) = (size, size, VerticalAlignment.Center);
            FlowDirection = M.FlowDirection.LeftToRight;   // a flag has the same sides in every language
        }

        internal bool HasPicture => _picture.Children.Count > 0;

        public override void Render(M.DrawingContext to)
        {
            var all = new A.Rect(Bounds.Size);
            using (to.PushGeometryClip(new M.EllipseGeometry(all)))
            using (to.PushTransform(A.Matrix.CreateScale(all.Width / 24, all.Height / 24)))
                foreach (var (fill, line, shape) in _picture.Children) to.DrawGeometry(fill?.Here, line?.Here, shape.Here);
            to.DrawEllipse(null, _rim, all.Deflate(0.5));
        }
    }
}
