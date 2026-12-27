#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerPDF.Controls
{
    /// <summary>One page of <see cref="SideTabs"/>: a Segoe MDL2 Assets icon and a name for its tab, and what the page shows.</summary>
    public sealed class SideTabPage
    {
        public SideTabPage(int icon, string name, UIElement content)
        {
            Icon = icon;
            Name = name;
            Content = content;
        }

        public int Icon { get; }
        public string Name { get; }
        public UIElement Content { get; }
    }

    /// <summary>
    /// Pages chosen from a column of tabs on their left. The app hands over its pages and nothing else: the tabs
    /// (<see cref="SideTabFace"/>), the page's face and line, 98SE's raised edge and the page's shadow
    /// (<see cref="PaneShade"/>) are drawn here, from the theme.
    /// <para>The column is as wide as its longest name. The tabs run over the page's left line, and the page has no corner
    /// beside the first tab while that one is open. A page brings its own margins, and scrolls by itself if it has to.</para>
    /// <para>The arrow keys walk over the tabs and Space opens one, as with any group of radio buttons.</para>
    /// </summary>
    public sealed class SideTabs : Grid
    {
        // 98SE alone shows its Windows 98 edges, through the same theme value the tabs read.
        private static readonly DependencyProperty RetroProperty = DependencyProperty.Register(
            "Retro", typeof(Visibility), typeof(SideTabs), new PropertyMetadata(Visibility.Collapsed, OnTheme));

        private static readonly DependencyProperty PageCornerProperty = DependencyProperty.Register(
            "PageCorner", typeof(CornerRadius), typeof(SideTabs), new PropertyMetadata(new CornerRadius(0), OnTheme));

        private readonly StackPanel _column = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        private readonly PaneShade _shade = new PaneShade();
        private readonly Border _page = new Border(), _grain = new Border { IsHitTestVisible = false };
        private readonly Grid _contents = new Grid();
        private readonly List<RadioButton> _tabs = new List<RadioButton>();
        private readonly string _group = "SideTabs" + Guid.NewGuid().ToString("N");
        private int _open;

        /// <summary>Another page is open now.</summary>
        public event Action? Opened;

        public SideTabs()
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _page.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
            _page.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            ThemeMotif.SetBaseBrush(_page, "ContentPaneBrush");
            ThemeMotif.SetPart(_page, MotifPart.Window);
            _grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            _grain.SetResourceReference(OpacityProperty, "GrainOpacity");

            // 98SE's raised page, in the same lines as its tabs.
            var raised = new Grid { IsHitTestVisible = false };
            raised.SetResourceReference(UIElement.VisibilityProperty,"RetroTabJoinVisibility");
            raised.Children.Add(Edge("BevelLightBrush", new Thickness(1, 1, 0, 0), 0));
            raised.Children.Add(Edge("BevelOuterDarkBrush", new Thickness(0, 0, 1, 1), 0));
            raised.Children.Add(Edge("BevelInnerLightBrush", new Thickness(1, 1, 0, 0), 1));
            raised.Children.Add(Edge("BevelDarkBrush", new Thickness(0, 0, 1, 1), 1));

            var layers = new Grid();
            layers.Children.Add(_grain);
            layers.Children.Add(raised);
            layers.Children.Add(_contents);
            _page.Child = layers;

            SetColumn(_shade, 1);
            SetColumn(_page, 1);
            Children.Add(_shade);
            Children.Add(_page);
            // Over the page, whose left line the open tab covers. The keyboard gets to it first all the same.
            Panel.SetZIndex(_column, 1);
            Children.Insert(0, _column);

            SetResourceReference(RetroProperty, "RetroTabJoinVisibility");
            SetResourceReference(PageCornerProperty, "PanelCornerRadius");
        }

        /// <summary>The page that shows, counted from 0.</summary>
        public int Open
        {
            get => _open;
            set
            {
                if (value < 0 || value >= _tabs.Count) throw new ArgumentOutOfRangeException(nameof(value));
                _tabs[value].IsChecked = true;
            }
        }

        /// <summary>The space of the page inside its line, where the open one lies. It has its size once the window is laid out.</summary>
        public FrameworkElement PageArea => _contents;

        /// <summary>How high this has to be for all the tabs and the tallest page, at a width. A window that gives it that
        /// height keeps its size from page to page and none of them scrolls. It can be asked before the window is shown.</summary>
        public double HeightFor(double width)
        {
            var all = new Size(double.PositiveInfinity, double.PositiveInfinity);
            _column.Measure(all);
            double page = Math.Max(0, width - _column.DesiredSize.Width - _page.Margin.Left - _page.BorderThickness.Left - _page.BorderThickness.Right);
            double tallest = 0;
            for (int i = 0; i < _contents.Children.Count; i++)
            {
                var content = _contents.Children[i];
                content.Visibility = Visibility.Visible;   // a closed page has no height
                Forget(content);
                content.Measure(new Size(page, double.PositiveInfinity));
                tallest = Math.Max(tallest, content.DesiredSize.Height);
                content.Visibility = i == _open ? Visibility.Visible : Visibility.Collapsed;
            }
            // At 125% the rounding of each row can add up to a few units more.
            const double rounding = 4;
            return Math.Max(_column.DesiredSize.Height, Math.Ceiling(tallest) + _page.BorderThickness.Top + _page.BorderThickness.Bottom + rounding);
        }

        // What changed inside a page tells the page itself only in the next layout. Until then it would answer with its old height.
        private static void Forget(UIElement element)
        {
            element.InvalidateMeasure();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                if (VisualTreeHelper.GetChild(element, i) is UIElement child) Forget(child);
        }

        /// <summary>The pages from top to bottom. The one that was open stays open when they come again.</summary>
        public void SetPages(IReadOnlyList<SideTabPage> pages)
        {
            _column.Children.Clear();
            _contents.Children.Clear();
            _tabs.Clear();
            if (_open >= pages.Count) _open = 0;
            for (int i = 0; i < pages.Count; i++)
            {
                int page = i;
                var tab = Tab(pages[i]);
                _tabs.Add(tab);
                _column.Children.Add(tab);
                tab.IsChecked = i == _open;   // in the column already, which hears where the Tab key goes from this
                tab.Checked += (_, _) => Show(page);
                _contents.Children.Add(pages[i].Content);
            }
            Refresh();
        }

        private void Show(int page)
        {
            if (page == _open) return;
            _open = page;
            Refresh();
            Opened?.Invoke();
        }

        private RadioButton Tab(SideTabPage page)
        {
            var icon = new TextBlock
            {
                Text = ((char)page.Icon).ToString(), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            // The open tab's name stands on a marker stroke where the theme has ink.
            var name = new Grid { VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new KillerFamily.Theming.MarkerBack { Words = page.Name, Margin = new Thickness(-7, -3, -8, -3) });
            name.Children.Add(new TextBlock { Text = page.Name });
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 16, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(icon);
            title.Children.Add(name);

            // The top tab's height and its 12 px title, as in KillerShell's Settings.
            var tab = new RadioButton { GroupName = _group, Content = title, Height = 26, FontSize = 12, Cursor = Cursors.Hand, Template = Template() };
#if NET48 || WINDOWS
            tab.FocusVisualStyle = null;   // the name takes the accent color instead
#endif
            tab.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
            AutomationProperties.SetName(tab, page.Name);
            tab.GotKeyboardFocus += (_, _) => Ink(tab, true);
            tab.LostKeyboardFocus += (_, _) => Ink(tab, false);
            return tab;
        }

        // The tab's face with the icon and the name over it.
        private static ControlTemplate Template()
        {
#if NET48 || WINDOWS
            var all = new FrameworkElementFactory(typeof(Grid));
            all.SetValue(BackgroundProperty, Brushes.Transparent);
            var face = new FrameworkElementFactory(typeof(SideTabFace));
            face.SetBinding(SideTabFace.IsHotProperty, new System.Windows.Data.Binding(nameof(IsMouseOver)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            all.AppendChild(face);
            all.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            return new ControlTemplate(typeof(RadioButton)) { VisualTree = all };
#else
            return new ControlTemplate(typeof(RadioButton)) { Make = _ =>
            {
                var face = new SideTabFace();
                face.Bind(SideTabFace.IsHotProperty, new Avalonia.Data.TemplateBinding(IsPointerOverProperty));
                var words = new ContentPresenter();
                words.Bind(ContentPresenter.ContentProperty, new Avalonia.Data.TemplateBinding(ContentControl.ContentProperty));
                var all = new Grid { Background = Brushes.Transparent };
                all.Children.Add(face);
                all.Children.Add(words);
                return all;
            } };
#endif
        }

        private static Border Edge(string brush, Thickness lines, double inside)
        {
            var edge = new Border { BorderThickness = lines, Margin = new Thickness(inside) };
            edge.SetResourceReference(Border.BorderBrushProperty, brush);
            return edge;
        }

        private static void OnTheme(DependencyObject d, DependencyPropertyChangedEventArgs e) => (d as SideTabs)?.Refresh();

        private bool Raised => GetValue(RetroProperty) is Visibility.Visible;

        // A closed tab's name is quiet, but Windows 98 wrote them all in black, and a contrast theme has no quiet color.
        private void Ink(RadioButton tab, bool keyed) => tab.SetResourceReference(Control.ForegroundProperty,
            keyed ? "PrimaryBrush" : Raised || _tabs.IndexOf(tab) == _open ||KillerFamily.Accessibility.HighContrastResources.GetIsActive(tab) ? "TextBrush" : "MutedTextBrush");

        private void Refresh()
        {
            if (_contents is null) return;   // a theme value arrived while the parts were still being built
            for (int i = 0; i < _tabs.Count; i++)
            {
                bool open = i == _open;
                Ink(_tabs[i], _tabs[i].IsKeyboardFocused);
                _contents.Children[i].Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                ((Grid)((StackPanel)_tabs[i].Content!).Children[1]).Children[0].Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_tabs.Count > 0) SideTabFace.Mark(_tabs.Cast<UIElement>().ToList(), _tabs[_open], atTop: true);

            // 98SE's page draws its own two lines, and the open tab covers both.
            var round = GetValue(PageCornerProperty) is CornerRadius corner ? corner : new CornerRadius(0);
            _page.BorderThickness = new Thickness(Raised ? 0 : 1);
            _page.Margin = _shade.Margin = new Thickness(Raised ? -2 : -1, 0, 0, 0);
            _page.CornerRadius = _grain.CornerRadius = _shade.Corners = new CornerRadius(_open == 0 ? 0 : round.TopLeft, round.TopRight, round.BottomRight, round.BottomLeft);
        }
    }
}
