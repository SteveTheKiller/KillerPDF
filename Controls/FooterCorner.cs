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
    /// and press look. The spacing lives here so no app can drift from it: 12 px after the version and
    /// after the portable link, and 25 px after the copyright, which ends the text 8 px before the corner
    /// grip's 13 px canvas, set 4 px in from the edge (steve-rules: the same 8 px in every app). The cell
    /// margin, its padding and the 98SE bevel come from the theme (FooterCellMargin, FooterCornerPadding,
    /// FooterBevel*). The app sets <see cref="VersionText"/>'s text, handles <see cref="VersionClick"/> and
    /// <see cref="PortableClick"/>, and shows <see cref="PortableText"/> when it runs portable.
    /// </summary>
    public sealed class FooterCorner : Grid
    {
        /// <summary>Space between the version label and the copyright.</summary>
        public const double VersionGap = 12;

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

            // The footer's own text color, dimmed. The card and pane edge colors are picked against a card, and
            // each one disappears into some theme's footer (Light, Malaise, Decay, Sepulchre).
            var divider = new Border { Width = 1, Height = 14, Margin = new Thickness(5, 0, 8, 0), Opacity = 0.4, IsHitTestVisible = false };
            divider.SetResourceReference(Border.BackgroundProperty, "TextFooter");
            divider.SetResourceReference(VisibilityProperty, "FooterVersionDividerVisibility");
            row.Children.Add(divider);

            VersionText = Text(VersionGap);
            VersionText.SetResourceReference(ToolTipProperty, "Str_TT_About");
            FooterLink.SetIsLink(VersionText, true);
            VersionText.MouseLeftButtonDown += (sender, e) => VersionClick?.Invoke(sender, e);
            row.Children.Add(VersionText);

            PortableText = Text(VersionGap);
            PortableText.Visibility = Visibility.Collapsed;
            PortableText.SetResourceReference(TextBlock.TextProperty, "Str_Portable");
            PortableText.SetResourceReference(ToolTipProperty, "Str_Portable_InstallTip");
            FooterLink.AddClickHandler(PortableText, (sender, e) => PortableClick?.Invoke(sender, e));
            row.Children.Add(PortableText);

            // The whole line is the link, so the pointer, the underline and the click all agree.
            Copyright = Text(CornerGap);
            Copyright.Text = "© 2026 Steve the Killer";
            Copyright.FlowDirection = FlowDirection.LeftToRight;
            FooterLink.SetNavigateUri(Copyright, CopyrightUri);
            row.Children.Add(Copyright);

            Children.Add(row);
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
