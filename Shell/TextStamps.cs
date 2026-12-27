using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerPDF.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    // Text stamps (#542) on the Sign card, below Initials: a template of text with the date and list variables,
    // resolved when it is placed. The placed stamp is an ordinary text box, with its frame grouped to it.
    public partial class MainWindow
    {
        // One library for every window, read once, so one window's save never writes over another's stamps.
        private static TextStampStore _textStampStore => TextStampStore.Shared;
        private TextStampTemplate? _pendingTextStampTemplate;
        private string? _pendingTextStampText;
        // The open Sign card's stamp list, which follows the window's height (#542).
        private ScrollViewer? _textStampScroll;
        private const string LastTextStampSetting = "TextStampLastUsed";

        private bool HasArmedPlacement => _pendingSignature is not null || _pendingTextStampText is not null;

        private void LoadTextStamps()
        {
            // Only the window that reads the file says it was damaged.
            if (_textStampStore.EnsureLoaded() && _textStampStore.PreservedDamagedFile is { } kept)
                Dispatcher.BeginInvoke(() => KillerDialog.Show(this,
                    string.Format(Loc("Str_Warn_TextStampsDamaged"), kept), Loc("Str_Dlg_AppTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Warning),
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        private void PersistTextStamps()
        {
            if (!_textStampStore.Persist()) SetStatus(Loc("Str_Err_TextStampSave"));
        }

        private void ArmTextStamp(TextStampTemplate? template, string? text)
        {
            _pendingTextStampTemplate = text is null ? null : template;
            _pendingTextStampText = text;
            if (text is not null) _pendingSignature = null;   // its setter also refreshes the placement hint
            else UpdateSignaturePlacementHint();
        }

        // The Text Stamps section of the Sign card: a tile per template, then New Stamp and Lists.
        private void AddTextStampSection(StackPanel stack, bool classicCaption)
        {
            stack.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Height = 1,
                Fill = (Brush)FindResource("CardBorderBrush"),
                Margin = new Thickness(4, 6, 4, 2)
            });
            stack.Children.Add(Marked(new TextBlock
            {
                Text = Loc("Str_TStamp_Section"),
                Foreground = (Brush)FindResource(classicCaption ? "MutedTextBrush" : "PrimaryBrush"),
                FontFamily = classicCaption ? UiKit.UiFont : UiKit.WordmarkFontPdf,
                FontWeight = classicCaption ? FontWeights.SemiBold : FontWeights.Normal,
                FontSize = classicCaption ? 11 : 18,
                Margin = classicCaption ? new Thickness(4, 6, 4, 2) : new Thickness(4, 6, 4, -2),
                Effect = classicCaption || KillerFamily.Theming.Marker.ThemeHasInk() ? null : new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 2, ShadowDepth = 1, Direction = 270, Opacity = 0.7 }
            }));

            TextStampLibrary library = _textStampStore.Library;
            _textStampScroll = null;
            if (library.Templates.Count > 0)
            {
                var list = new StackPanel();
                foreach (TextStampTemplate template in library.Templates) list.Children.Add(TextStampTile(template));
                // Starts at the old fixed height; FitTextStampList grows it once the card is laid out.
                _textStampScroll = new ScrollViewer
                {
                    MaxHeight = TextStampListLayout.ShortestList, Content = list,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                };
                stack.Children.Add(_textStampScroll);
            }
            else
            {
                stack.Children.Add(new TextBlock
                {
                    Text = Loc("Str_TStamp_None"),
                    Foreground = (Brush)FindResource("MutedTextBrush"),
                    FontFamily = UiKit.UiFont, FontSize = 11, FontStyle = FontStyles.Italic,
                    Margin = new Thickness(4, 2, 4, 6), HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            var row = new Grid { Margin = new Thickness(4, 8, 4, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var create = UiKit.Make(Loc("Str_TStamp_New"), accent: true);
            create.HorizontalAlignment = HorizontalAlignment.Stretch;
            create.Margin = new Thickness(0, 0, 3, 0);
            System.Windows.Automation.AutomationProperties.SetAutomationId(create, "NewTextStamp");
            create.Click += (_, _) => EditTextStamp(null);
            var lists = UiKit.Make(Loc("Str_TStamp_Lists"), accent: false);
            lists.HorizontalAlignment = HorizontalAlignment.Stretch;
            lists.Margin = new Thickness(3, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetAutomationId(lists, "TextStampLists");
            lists.Click += (_, _) => EditTextStampLists();
            Grid.SetColumn(lists, 1);
            row.Children.Add(create);
            row.Children.Add(lists);
            stack.Children.Add(row);
        }

        // The stamp list reaches down to the bottom of the document area. It runs once the card is laid out, and again
        // when the window resizes or the card is dragged, since a card moved up has more room below it.
        private void FitTextStampList(FrameworkElement card, FrameworkElement bounds)
        {
            if (_textStampScroll is not { } scroll || !ReferenceEquals(card, _signaturePopup)) return;
            double rowHeight = scroll.Content is Panel { Children.Count: > 0 } list ? list.Children[0].RenderSize.Height : 0;
            scroll.MaxHeight = TextStampListLayout.ListHeight(bounds.ActualHeight, card.Margin.Top,
                card.ActualHeight, scroll.ActualHeight, rowHeight);
        }

        // The list opens with the stamp picked last in view, so a long list does not start over at the top.
        private void ScrollToLastTextStamp()
        {
            if (_textStampScroll is not { Content: Panel list } scroll || list.Children.Count == 0) return;
            int index = TextStampListLayout.IndexOf(_textStampStore.Library.Templates, App.GetSetting(LastTextStampSetting));
            if (index < 0 || index >= list.Children.Count) return;
            var tops = list.Children.OfType<UIElement>().Select(row => row.TranslatePoint(new Point(), list).Y).ToList();
            double rowHeight = list.Children[index].RenderSize.Height;
            scroll.ScrollToVerticalOffset(TextStampListLayout.OpeningOffset(index, tops, rowHeight, scroll.ViewportHeight));
        }

        private UIElement TextStampTile(TextStampTemplate template)
        {
            string preview = TextStampTokens.Resolve(template.Text, DateTime.Now,
                TextStampPreview.Defaults(_textStampStore.Library.Variables));
            var tile = new SavedSignatureButton(Loc("Str_TStamp_Section") + ": " + template.Name, mouse => ChooseTextStamp(template))
            {
                Background = Brushes.White,
                BorderBrush = _swatchDimBorder,
                BorderThickness = new Thickness(1),
                Style = (Style)FindResource("DarkButton"),
                Margin = new Thickness(4, 2, 4, 2),
                Padding = new Thickness(4),
                Cursor = Cursors.Hand,
                Height = 44,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new Viewbox
                {
                    Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, IsHitTestVisible = false,
                    Child = ((Border)TextStampPreview.Build(template, preview)).Child is Border stamp
                        ? Detach(stamp) : new TextBlock { Text = preview }
                }
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(tile, "TextStamp_" + template.Id);
            tile.MouseEnter += (s, _) => ((Button)s!).BorderBrush = (Brush)FindResource("PrimaryBrush");
            tile.MouseLeave += (s, _) => ((Button)s!).BorderBrush = _swatchDimBorder;

            var grid = new Grid();
            grid.Children.Add(tile);
            grid.Children.Add(TileAction(char.ConvertFromUtf32(0xE74D), Loc("Str_Ctx_BmDelete") + ": " + template.Name, "DeleteTextStamp_" + template.Id, 2,
                "DangerRed", () =>
                {
                    _textStampStore.Library.Templates.Remove(template);
                    PersistTextStamps();
                    ShowSignaturePopup();
                }));
            grid.Children.Add(TileAction("", Loc("Str_TStamp_Edit") + ": " + template.Name, "EditTextStamp_" + template.Id, 22,
                "PrimaryBrush", () => EditTextStamp(template)));
            return grid;

            static Border Detach(Border stamp)
            {
                if (stamp.Parent is Border host) host.Child = null;
                return stamp;
            }
        }

        private Button TileAction(string glyph, string name, string automationId, double right, string brushKey, Action click)
        {
            var button = new Button
            {
                Content = glyph, FontSize = 10,
                Width = 18, Height = 18,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, right, 0),
                Background = new SolidColorBrush(Color.FromArgb(200, 30, 30, 30)),
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Padding = new Thickness(0),
                Style = (Style)FindResource("ToolbarButton")
            };
            button.SetResourceReference(Control.ForegroundProperty, brushKey);
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            System.Windows.Automation.AutomationProperties.SetAutomationId(button, automationId);
            button.Click += (_, _) => click();
            return button;
        }

        private void EditTextStamp(TextStampTemplate? existing)
        {
            TextStampLibrary library = _textStampStore.Library;
            var working = new TextStampLibrary { Variables = library.Variables, Templates = library.Templates };
            var dialog = new TextStampEditorDialog(this, working, existing);
            dialog.ShowDialog();
            // The lists can change from the editor even when the stamp itself is cancelled.
            bool listsChanged = !ReferenceEquals(working.Variables, library.Variables);
            if (listsChanged) library.Variables = working.Variables;
            if (dialog.Saved)
            {
                int index = existing is null ? -1 : library.Templates.IndexOf(existing);
                if (index >= 0) library.Templates[index] = dialog.Result;
                else library.Templates.Add(dialog.Result);
            }
            if (dialog.Saved || listsChanged) PersistTextStamps();
            ShowSignaturePopup();
        }

        private void EditTextStampLists()
        {
            var dialog = new TextStampListsDialog(this, _textStampStore.Library.Variables);
            dialog.ShowDialog();
            if (dialog.Saved)
            {
                _textStampStore.Library.Variables = dialog.Result;
                TextStampTokens.RenameVariables(_textStampStore.Library, dialog.Renames);
                PersistTextStamps();
            }
            ShowSignaturePopup();
        }

        // A template with lists asks for them first; the date is read when it is chosen, so the stamp says now.
        private void ChooseTextStamp(TextStampTemplate template)
        {
            App.SetSetting(LastTextStampSetting, template.Id);
            HideSignaturePopup();
            DateTime now = DateTime.Now;
            IReadOnlyList<TextStampVariable> lists = TextStampTokens.ListVariables(template.Text, _textStampStore.Library.Variables);
            string? text;
            if (lists.Count == 0) text = TextStampTokens.Resolve(template.Text, now, new Dictionary<string, string>());
            else
            {
                var picker = new TextStampPickDialog(this, template, lists, now);
                picker.ShowDialog();
                text = picker.Resolved;
            }
            if (text is null)
            {
                ShowSignaturePopup();
                return;
            }
            SetTool(EditTool.Signature);
            ArmTextStamp(template, text);
            _annotationCanvas.Cursor = Cursors.Cross;
            SetStatus(Loc("Str_St_PlaceTextStamp"));
        }

        /// <summary>Places the armed text stamp with its top-left at the click; false when none is armed.</summary>
        internal bool PlaceTextStamp(Point position, int pageIndex)
        {
            if (_pendingTextStampTemplate is not { } template || _pendingTextStampText is not { } text) return false;
            (int w, int h) = _renderDims.TryGetValue(pageIndex, out var dims) ? dims : (0, 0);
            double pageWidth = w > 0 ? w : double.MaxValue, pageHeight = h > 0 ? h : double.MaxValue;
            double pointsPerUnit = h > 0 ? PointsPerCanvasUnit(pageIndex, h) : 1;
            IReadOnlyList<PageAnnotation> stamp = TextStampPlacement.Build(template, text, pageIndex, position,
                pageWidth, pageHeight, pointsPerUnit);

            // One undo step takes the text and its frame off together.
            ActiveViewer.PushPageSnapshotUndoExt(pageIndex);
            if (!_annotations.TryGetValue(pageIndex, out var list)) _annotations[pageIndex] = list = [];
            list.AddRange(stamp);
            MarkDirty(true);
            ArmTextStamp(null, null);
            RenderAllAnnotations(pageIndex);
            SetTool(EditTool.Select);
            var box = stamp.OfType<TextAnnotation>().First();
            SelectAnnotation(box, new Rect(box.Position, box.FootprintSize));
            SetStatus(Loc("Str_St_TextStampPlaced"));
            return true;
        }
    }
}
