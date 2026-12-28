using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerPDF.Services;

namespace KillerPDF.Shell
{
    // The menu commands Customize Toolbar can turn into buttons (#588, Services/MenuCommands.cs). A button is made only once its
    // command is in the toolbar's arrangement. From then on it is a toolbar unit like the others: it has a row in the More menu,
    // follows the caption and icon settings, and moves to the More menu when the window is narrow.
    public partial class MainWindow
    {
        /// <summary>One line in Customize Toolbar. <paramref name="FromMenu"/>: a menu command, which can also be on neither list.</summary>
        internal sealed record ToolbarChoice(string Id, string Glyph, string LabelKey, bool FromMenu);

        // In front of a label key: the caption a button has room for, without the dots its menu shows. Loc reads it.
        private const char ButtonCaption = '~';
        private const string TurnLeftGlyph = "TurnLeft";
        private const string TurnOverGlyph = "TurnOver";
        private const string FullScreenGlyph = "FullScreen";

        private static string MenuCommandCaption(string labelKey)
            => TileCaptions.ShortKeys.TryGetValue(labelKey, out string? shorter) ? Loc(shorter) : Loc(labelKey).TrimEnd('.', '…').TrimEnd();

        // The icon font has one turn arrow, so the left turn is that one flipped, as in the menus. It has nothing for half a turn,
        // and its full screen icon is the arrow Poster and Bleed repair have too, so those two are drawn.
        private static string MenuCommandGlyph(MenuCommand command) => command.Id switch
        {
            "rotateleft" => TurnLeftGlyph,
            "upsidedown" => TurnOverGlyph,
            "fullscreen" => FullScreenGlyph,
            _ => command.Glyph,
        };

        /// <summary>The icon the kit draws in this glyph's place, or None. The last three are only in the icon font of Windows 11, so
        /// on Windows 10 they would be an empty box. Every tile and toolbar button asks here.</summary>
        private static KillerFamily.Controls.IconDrawing DrawnInPlaceOf(string glyph) => glyph switch
        {
            TurnOverGlyph => KillerFamily.Controls.IconDrawing.UpsideDown,
            FullScreenGlyph => KillerFamily.Controls.IconDrawing.FourCorners,
            "\uE7C2" => KillerFamily.Controls.IconDrawing.MoveArrows,
            "\uF012" => KillerFamily.Controls.IconDrawing.ZippedFolder,
            "\uEDE0" => KillerFamily.Controls.IconDrawing.Strikethrough,
            _ => KillerFamily.Controls.IconDrawing.None,
        };

        private List<ToolbarChoice> ToolbarChoices() =>
        [
            .. _toolbarUnits.Where(unit => MenuCommands.Find(unit.Id) is null).Select(unit => new ToolbarChoice(unit.Id, unit.Glyph, unit.LabelKey, false)),
            .. MenuCommands.All.Select(command => new ToolbarChoice(command.Id, MenuCommandGlyph(command), command.LabelKey, true)),
        ];

        /// <summary>Makes the buttons the arrangement asks for and drops the ones it no longer has. True when anything changed.</summary>
        private bool SyncMenuCommandButtons()
        {
            var wanted = _toolbarLayout.Left.Concat(_toolbarLayout.Right).Concat(_toolbarLayout.More)
                .Select(MenuCommands.Find).OfType<MenuCommand>().ToList();
            var gone = _toolbarUnits.Where(unit => MenuCommands.Find(unit.Id) is { } command && !wanted.Contains(command)).ToList();
            foreach (ToolbarUnit unit in gone)
            {
                _toolbarUnits.Remove(unit);
                _toolbarButtons.RemoveAll(item => ReferenceEquals(item.btn, unit.Main));
                (unit.Bar.Parent as Panel)?.Children.Remove(unit.Bar);
                OverflowMenuPanel.Children.Remove(unit.Overflow);
            }
            var added = wanted.Where(command => _toolbarUnits.All(unit => unit.Id != command.Id)).ToList();
            foreach (MenuCommand command in added)
            {
                var button = new Button { Style = (Style)FindResource("ToolbarButton") };
                button.Click += (_, _) => RunMenuCommand(command.Id, button);
                string glyph = MenuCommandGlyph(command);
                AddToolbarUnit(command.Id, button, button, null, glyph, command.LabelKey, command.Cap, (_, _) => RunMenuCommand(command.Id, OverflowChevron));
                _toolbarButtons.Add((button, glyph, ButtonCaption + command.LabelKey));
            }
            return gone.Count + added.Count > 0;
        }

        // Runs with ApplyShortcutTooltips, so the names follow the language and the keys follow a remap.
        private void ApplyMenuCommandTips()
        {
            foreach (ToolbarUnit unit in _toolbarUnits)
            {
                if (MenuCommands.Find(unit.Id) is not { } command) continue;
                string name = Loc(command.LabelKey).TrimEnd('.', '…').TrimEnd();
                unit.Main.ToolTip = command.Cap is null ? name : WithGesture(name, command.Cap);
                AutomationProperties.SetName(unit.Main, name);
            }
        }

        private bool HasMenuCommandButton(string id) => _toolbarUnits.Any(unit => unit.Id == id);

        // Called after each click and key and when the window comes to the front.
        private void RefreshQuietMenuCommands()
        {
            if (_toolbarUnits.Any(unit => MenuCommands.ChangesQuietly(unit.Id))) ScheduleToolbarAvailabilityRefresh();
        }

        private bool CanRemovePassword => _openedFromProtected && !_restrictedByCertificate;

        private bool CanClearPage(int pageIdx)
            => (_annotations.TryGetValue(pageIdx, out var pageMarks) && pageMarks.Count > 0) || ActiveViewer.HasPendingAnnotationExt;

        // The page a menu gets from the click is the selected page here, as on the Save and OCR menus.
        private void RunMenuCommand(string id, UIElement from)
        {
            int page = PageList.SelectedIndex;
            var click = new RoutedEventArgs();
            switch (id)
            {
                case "import": ImportImages_Click(this, click); break;
                case "scan": ScanToPdf(); break;
                case "convertoffice": ConvertOfficeDocument(); break;
                case "saveas": SaveAs_Click(this, click); break;
                case "reducesize": ReduceFileSize_Click(this, click); break;
                case "zip": CompressToZip_Click(this, click); break;
                case "exportimages": ExportImages_Click(this, click); break;
                case "exportdocument": ExportDocument_Click(this, click); break;
                case "exporttable": ExportTable(page); break;
                case "removepassword": RemovePassword(); break;
                case "protect": OpenProtectDialog(); break;
                case "ocrregion": BeginOcrRegion(); break;
                case "searchablepdf": MakeSearchablePdf(); break;
                case "scantotext": ConvertScanToText(); break;
                case "extracttext": ExtractAllText(); break;
                case "ocrlanguage": OpenOcrLanguages(from); break;
                case "back": NavHistoryGo(true); break;
                case "forward": NavHistoryGo(false); break;
                case "rotateleft": RotatePages_Click(-90); break;
                case "upsidedown": RotatePages_Click(180); break;
                case "rotateright": RotatePages_Click(90); break;
                case "duplicate": DuplicatePage(page); break;
                case "insertblank": InsertBlankPage(page); break;
                case "addblank": AddBlankPageAtEnd(); break;
                case "insertpages": _ = InsertPagesAt(page); break;
                case "exportpage": ExportSelectedPagesAsImages(); break;
                case "fixorientation": FixPageOrientation(); break;
                case "straighten": StraightenScannedPages(); break;
                case "dividespreads": DivideSpreads(); break;
                case "reverse": ReversePageOrder(); break;
                case "rasterize": RasterizeRegion(page); break;
                case "extractimage": ExtractImage(page); break;
                case "paragraph": EditParagraph(page); break;
                case "clearpage": ActiveViewer.ClearPageAnnotationsExt(page); break;
                case "paste": PasteInView(page); break;
                case "selectall": SelectAllInView(); break;
                case "deleteselected": DeleteSelected(); break;
                case "bookmode": ToggleBookMode(); break;
                case "fullscreen": ToggleFullScreen(); break;
                case "converttopdf": ConvertNativeDocumentToPdf(); break;
            }
            RefreshQuietMenuCommands();
        }

        // The Language tile's list, under the button instead of beside the tile.
        private void OpenOcrLanguages(UIElement from)
        {
            var menu = MakeThemedMenu();   // not a card, which is too narrow for the two columns
            MenuItem list = BuildLanguageMenu();
            foreach (object row in list.Items.Cast<object>().ToList())
            {
                list.Items.Remove(row);
                menu.Items.Add(row);
            }
            menu.PlacementTarget = from;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
