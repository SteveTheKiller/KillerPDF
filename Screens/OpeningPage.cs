using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace KillerPDF.Screens
{
    /// <summary>What is in front while no document is open: the icon and the sign, opening a document,
    /// scanning one with the camera, and the copyright line. Recent documents are in the side panel.
    /// Held sideways, the sign is on one side and the buttons on the other, so all of it is in sight.</summary>
    internal sealed class OpeningPage : Page
    {
        private readonly StackPanel _sign = new() { Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        private readonly StackPanel _actions = new() { Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        private readonly Grid _all = new() { MaxWidth = 420, Margin = new(28, 24), VerticalAlignment = VerticalAlignment.Center };
        private bool? _sideways;

        internal OpeningPage(AppView app) : base(app)
        {
            var icon = Kit.AppIcon(112);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            _sign.Children.Add(icon);
            // The sign shrinks to fit a narrow screen and is never cut off.
            // It opens About, which has no other way in before a document is open.
            var name = K.Wordmark(40);
            name.Margin = new(0, 0, 0, 12);   // room for the drip, which the button would cut off
            var about = K.Button(new Viewbox { Child = name, StretchDirection = StretchDirection.DownOnly }, W.Name("TT_About"), () => App.Show(new AboutPage(App)), 0);
            about.Padding = default;
            _sign.Children.Add(about);
            // The first screen keeps its words beside the icons: nobody has learned them yet.
            _actions.Children.Add(K.Primary("open", W.Name("TT_Open"), App.Open, words: true));
            if (App.Host.Camera != null)
            {
                var camera = K.Act("camera", W["Scan_Start"], App.Scan, words: true);
                camera.HorizontalAlignment = HorizontalAlignment.Stretch;
                camera.MinHeight = 50;
                _actions.Children.Add(camera);
            }
            var blank = K.Act("blank", W["KS_NewBlank"], () => App.Show(new BlankPage(App)), words: true);
            blank.HorizontalAlignment = HorizontalAlignment.Stretch;
            blank.MinHeight = 50;
            _actions.Children.Add(blank);
            _all.Children.AddRange([_sign, _actions]);
            Arrange(sideways: false);
            Child = new DockPanel { Children = { Copyright(), Dialogs.Scroll(_all) } };
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == BoundsProperty && Bounds.Width > 0) Arrange(Bounds.Width > Bounds.Height * 1.2);
        }

        private void Arrange(bool sideways)
        {
            if (_sideways == sideways) return;
            _sideways = sideways;
            _all.ColumnDefinitions = sideways ? new("*,*") : new("*");
            _all.RowDefinitions = sideways ? new("*") : new("Auto,Auto");
            (_all.MaxWidth, _all.ColumnSpacing, _all.RowSpacing) = sideways ? (760, 36, 0) : (420, 0, 36);
            Grid.SetColumn(_actions, sideways ? 1 : 0);
            Grid.SetRow(_actions, sideways ? 0 : 1);
        }
    }
}
