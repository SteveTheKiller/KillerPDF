#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerFamily.Controls
{
    /// <summary>
    /// The right end of every app's footer: the version label, which opens the app's About card, the
    /// portable link, which opens the install dialog and shows only while the app runs portable, and the
    /// copyright, which links to thekiller.net. All three are <see cref="FooterLink"/>s with the same hover
    /// and press look. The spacing lives here so no app can drift from it: a <see cref="FooterDivider"/>, 8 px clear on
    /// each side, before the version and between the texts, and 25 px after the copyright, which ends the text 8 px before the corner
    /// grip's 13 px canvas, set 4 px in from the edge (the same 8 px in every app). The cell
    /// margin, its padding and the 98SE bevel come from the theme (FooterCellMargin, FooterCornerPadding,
    /// FooterBevel*). The app sets <see cref="VersionText"/>'s text, handles <see cref="VersionClick"/> and
    /// <see cref="PortableClick"/>, and shows <see cref="PortableText"/> when it runs portable.
    /// </summary>
    public sealed class FooterCorner : Grid
    {
        /// <summary>Space after the copyright: 8 px of it is clear of the 17 px the corner grip takes.</summary>
        public const double CornerGap = 25;

        /// <summary>The version label. The app sets its text, such as "v1.9.3".</summary>
        public TextBlock VersionText { get; }

        /// <summary>The portable link, collapsed until the app shows it for a portable copy.</summary>
        public TextBlock PortableText { get; }

        /// <summary>The copyright line, a link to thekiller.net.</summary>
        public TextBlock Copyright { get; }

        /// <summary>The address the copyright opens.</summary>
        public const string CopyrightUri = "https://thekiller.net";

        /// <summary>The version label was clicked; the app opens its About card.</summary>
        public event MouseButtonEventHandler? VersionClick;

        /// <summary>The portable link was clicked; the app opens its install dialog.</summary>
        public event RoutedEventHandler? PortableClick;

        public FooterCorner()
        {
            HorizontalAlignment = HorizontalAlignment.Right;
            SetResourceReference(MarginProperty, "FooterCellMargin");

            // The 98SE sunken cell; both borders are 0 thick on the other themes.
            var dark = new Border { IsHitTestVisible = false };
            dark.SetResourceReference(Border.BorderBrushProperty, "FooterBevelDarkBrush");
            dark.SetResourceReference(Border.BorderThicknessProperty, "FooterCellLightThickness");
            Panel.SetZIndex(dark, 2);
            var light = new Border { IsHitTestVisible = false };
            light.SetResourceReference(Border.BorderBrushProperty, "FooterBevelLightBrush");
            light.SetResourceReference(Border.BorderThicknessProperty, "FooterCellDarkThickness");
            Panel.SetZIndex(light, 2);
            Children.Add(dark);
            Children.Add(light);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            row.SetResourceReference(MarginProperty, "FooterCornerPadding");

            // 98SE's sunken cells already part the status from the version.
            var divider = new FooterDivider { Margin = new Thickness(5, 0, FooterDivider.Gap, 0) };
            divider.SetResourceReference(VisibilityProperty, "FooterVersionDividerVisibility");
            row.Children.Add(divider);

            VersionText = Text(0);
            VersionText.SetResourceReference(ToolTipProperty, "Str_TT_About");
            FooterLink.SetIsLink(VersionText, true);
            VersionText.MouseLeftButtonDown += (sender, e) => VersionClick?.Invoke(sender, e);
            row.Children.Add(VersionText);
            row.Children.Add(new FooterDivider());

            PortableText = Text(0);
            PortableText.Visibility = Visibility.Collapsed;
            PortableText.SetResourceReference(TextBlock.TextProperty, "Str_Portable");
            PortableText.SetResourceReference(ToolTipProperty, "Str_Portable_InstallTip");
            FooterLink.AddClickHandler(PortableText, (sender, e) => PortableClick?.Invoke(sender, e));
            row.Children.Add(PortableText);
            row.Children.Add(new FooterDivider { Beside = PortableText });

            // The whole line is the link, so the pointer, the underline and the click all agree.
            Copyright = Text(CornerGap);
            Copyright.Text = "© 2026 Steve the Killer";
            Copyright.FlowDirection = FlowDirection.LeftToRight;
            FooterLink.SetNavigateUri(Copyright, CopyrightUri);
            row.Children.Add(Copyright);

            Children.Add(row);

            // 98SE's text is at full strength, on a gray that swallows a paler one. Its sunken cell tells the theme here.
            TextBlock[] texts = [VersionText, PortableText, Copyright];
            double[]? usual = null;   // what the texts go back to, while 98SE is on
            LayoutUpdated += (_, _) =>
            {
                bool classic = dark.BorderThickness.Left > 0;
                if (classic == usual is not null) return;
                double[]? back = usual;
                usual = classic ? [FooterLink.GetRest(texts[0]), FooterLink.GetRest(texts[1]), FooterLink.GetRest(texts[2])] : null;
                for (int i = 0; i < texts.Length; i++) FooterLink.SetRest(texts[i], back?[i] ?? 1);
            };
        }

        private static TextBlock Text(double gap)
        {
            var text = new LinkText { Opacity = 0.75, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, gap, 0) };
            TextOptions.SetTextFormattingMode(text, TextFormattingMode.Ideal);
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextFooter");
            text.SetResourceReference(TextBlock.FontFamilyProperty, "BrandSansFont");
            return text;
        }
    }
}
