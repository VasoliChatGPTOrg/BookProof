using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Vipl.BookProof.EpubNavigation;
using Path = Avalonia.Controls.Shapes.Path;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    [ AvaloniaFact( DisplayName = "Interactive controls keep 24 px targets and status actions grow with larger text instead of clipping" ) ]
    public void InteractiveControlsKeep24PxTargets()
    {
        const double target = 24;
        const double tolerance = .5;
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );

        foreach ( var mode in new[] { "mode-edit", "mode-compare" } )
        {
            Execute( studio, mode );
            studio.UpdateLayout();
            var small = studio.GetVisualDescendants()
                .OfType<Button>()
                .Where( button => Measured( button ) && ( button.Bounds.Width < target - tolerance || button.Bounds.Height < target - tolerance ) )
                .Select( button => $"{button.Name ?? button.GetType().Name} \"{AutomationProperties.GetName( button )}\" {button.Bounds.Width:0}x{button.Bounds.Height:0}" )
                .Distinct()
                .ToArray();
            Assert.True( small.Length == 0, $"{mode}: {small.Length} targets below {target} px: " + string.Join( "; ", small.Take( 20 ) ) );
        }

        studio.FontSize = 26;
        studio.Resources[ "Studio.Layout.EditorMode.FontSize" ] = 22d;
        studio.UpdateLayout();
        var clipped = studio.GetVisualDescendants()
            .OfType<Button>()
            .Where( button => button.IsEffectivelyVisible && ( button.Classes.Contains( "studio-status-action" ) || button.Classes.Contains( "studio-editor-mode" ) ) )
            .SelectMany( button => button.GetVisualDescendants().OfType<TextBlock>().Where( text => text.IsEffectivelyVisible && !string.IsNullOrEmpty( text.Text ) &&
                ( button.Bounds.Height + tolerance < text.DesiredSize.Height || text.Bounds.Height + tolerance < text.DesiredSize.Height ||
                    ReferenceEquals( text.TextTrimming, TextTrimming.None ) && text.Bounds.Width + tolerance < text.DesiredSize.Width ) ) )
            .Select( text => text.Text )
            .ToArray();
        Assert.True( clipped.Length == 0, "Status actions clipped larger text: " + string.Join( ", ", clipped ) );
        var status = studio.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( "studio-status" ) );
        Assert.True( studio.Shell.RowDefinitions[ ^ 1 ].ActualHeight + tolerance >= status.DesiredSize.Height && status.Bounds.Height + tolerance >= studio.ValidationStatus.Bounds.Height,
            "The status bar row clipped its larger text" );
        return;

        // Gallery paging arrows are the documented exception: the full-size expand button beside them reaches every card.
        static bool Measured( Button button ) => button is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, TemplatedParent: not TreeViewItem } && !button.Classes.Contains( "studio-gallery-page" ) &&
                                                 !button.GetVisualAncestors().Any( ancestor => ancestor is ScrollBar or Slider or TextEditor or DocumentFlowPanel );
    }

    [ AvaloniaFact( DisplayName = "Workspace skin controls shell defaults and updates ribbon density in an open window" ) ]
    public void WorkspaceSkinControlsShellDefaults()
    {
        const string workspace = "Studio.Layout.Shell.WorkspaceColumns";
        const string ribbon = "Studio.Layout.Ribbon.CommandGap";
        var resources = Application.Current!.Resources;
        try
        {
            resources[ workspace ] = "280,5,*,5,260";
            resources[ ribbon ] = 5d;
            var studio = OpenStudio();
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Assert.Equal( 280, studio.Body.ColumnDefinitions[ 0 ].Width.Value );
            var commands = studio.Ribbon.GetVisualDescendants().OfType<StackPanel>()
                .First( container => container.Classes.Contains( "studio-ribbon-commands" ) );
            Assert.Equal( 5, commands.Spacing );
            resources[ ribbon ] = 9d;
            Dispatcher.UIThread.RunJobs();
            Assert.True( commands.Spacing == 9 && studio.Body.ColumnDefinitions[ 0 ].Width.Value == 280 );
            studio.CloseTestSession();
        }
        finally
        {
            resources.Remove( workspace );
            resources.Remove( ribbon );
        }
    }

    [ AvaloniaFact( DisplayName = "Skin resources set dialog defaults and live constraints while preserving user sizing and dark appearance" ) ]
    public void SkinResourcesSetDialogDefaults()
    {
        var owner = OpenStudio();
        const string key = "Studio.Layout.SourceViewDialog.Width";
        const string minimum = "Studio.Layout.SourceViewDialog.MinWidth";
        var resources = Application.Current!.Resources;
        try
        {
            resources[ key ] = 610d;
            resources[ minimum ] = 460d;
            var dialog = Track( new DialogViewWindow( new SourceViewDialog( new( 13, 1, false ) ) ) );
            dialog.Show( owner );
            Dispatcher.UIThread.RunJobs();
            Assert.True( dialog is { Width: 610, MinWidth: 460 } );
            resources[ key ] = 660d;
            resources[ minimum ] = 480d;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal( 480, dialog.MinWidth );
            StudioAppearance.Show( AppearancePreference.Dark );
            Dispatcher.UIThread.RunJobs();
            Assert.Equal( 480, dialog.MinWidth );
            dialog.Width = 720;
            resources[ key ] = 680d;
            Dispatcher.UIThread.RunJobs();
            Assert.True( dialog.Width == 720, "A skin update must not override local user sizing." );
            dialog.Close();
            var next = Track( new DialogViewWindow( new SourceViewDialog( new( 13, 1, false ) ) ) );
            next.Show( owner );
            Dispatcher.UIThread.RunJobs();
            Assert.True( next is { Width: 680, MinWidth: 480 } );
            next.Close();
        }
        finally
        {
            resources.Remove( key );
            resources.Remove( minimum );
        }
    }

    // Introduced by commit 7230f37a ("Centralize markup policies, error resources and theme geometry"); no issue is
    // recorded for it. It protects the rule in AGENTS.md that dialog geometry comes from Themes/StudioLayout.axaml, or since
    // #677 and #649 from the theme file of the module that owns the dialog, and yields to explicit sizes.
    [ AvaloniaFact( DisplayName = "All specialized dialog constructors accept dimension overrides from their named skin roles" ) ]
    public void DialogConstructorsAcceptDimensionOverrides()
    {
        var owner = OpenStudio();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Text</p></body></html>";
        var target = SourceLanguage.Describe( source, source.IndexOf( "Text", StringComparison.Ordinal ), source.IndexOf( "Text", StringComparison.Ordinal ) );
        ( string Role, Func<Window> Create )[] cases = [
            ( "SourceLineDialog", () => new DialogViewWindow( new SourceLineDialog( "chapter.xhtml", [ 20, 30 ], new( 1, 1 ) ) ) ),
            ( "SourceCleanupDialog", () => new DialogViewWindow( new SourceCleanupDialog( source ) ) ),
            ( "StyleEditorDialog", () => new DialogViewWindow( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ) ),
            ( "PresentationDialog", () => new DialogViewWindow( new PresentationDialog( new(), 1 ) ) ),
            ( "PdfRegionDialog", () => new DialogViewWindow( new PdfRegionDialog( new( new string( 'a', 64 ), 1, .1, .1, .5, .5 ), 3 ) ) ),
            ( "SourceViewDialog", () => new DialogViewWindow( new SourceViewDialog( new( 13, 1, false ) ) ) ),
            ( "SourceTagDialog", () => new DialogViewWindow( new SourceTagDialog( true ) ) ),
            ( "LanguageDialog", () => new DialogViewWindow( new LanguageDialog( "chapter.xhtml", target, true ) ) ),
            ( "CommandPaletteWindow", () => new DialogViewWindow( new SearchPalette( _ => [] ) ) )
        ];
        foreach ( var ( role, create ) in cases )
        {
            var key = "Studio.Layout." + role + ".Width";
            try
            {
                Application.Current!.Resources[ key ] = 1150d;
                var dialog = Track( create() );
                dialog.Show( owner );
                Dispatcher.UIThread.RunJobs();
                Assert.True( dialog.Width == 1150, role + " ignored its skin width." );
                dialog.Close();
            }
            finally
            {
                Application.Current!.Resources.Remove( key );
            }
        }
    }

    // Introduced by commit a274d082 ("Move dialog spacing, titles and form geometry into the theme"); no issue is
    // recorded for it. It protects the rule in AGENTS.md that shared-control geometry lives in Themes/StudioLayout.axaml and,
    // since #677 and #649, that of a module's dialogs in the module's theme file.
    [ AvaloniaFact( DisplayName = "Dialog panels titles fields actions and label pairs take their spacing from skin roles" ) ]
    public void DialogPartsTakeSpacingFromSkin()
    {
        var owner = OpenStudio();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Text</p></body></html>";
        var offset = source.IndexOf( "Text", StringComparison.Ordinal );

        var language = Open( new DialogViewWindow( new LanguageDialog( "chapter.xhtml", SourceLanguage.Describe( source, offset, offset ), true ) ) );
        Assert.True( Classed<StackPanel>( language, "studio-dialog-fields" ).Margin == Inset( "LanguageDialog.FieldsInset" ) && Classed<StackPanel>( language, "studio-dialog-actions" ).Margin == Inset( "Dialog.ActionsInset" ) );
        var view = Open( new DialogViewWindow( new SourceViewDialog( new( 13, 1, false ) ) ) );
        var viewFields = Classed<StackPanel>( view, "studio-dialog-form" );
        Assert.True( viewFields.Spacing == StudioLayout.Number( "Dialog.FormGap" ) && Classed<ScrollViewer>( view, "studio-dialog-scroll" ).Padding == Inset( "Dialog.ScrollInset" ) );
        var tag = Open( new DialogViewWindow( new SourceTagDialog( true ) ) );
        Assert.True( Classed<StackPanel>( tag, "studio-dialog-panel" ).Spacing == StudioLayout.Number( "Dialog.PanelGap" ) && Classed<TextBlock>( tag, "studio-dialog-title" ).FontSize == StudioLayout.Number( "Dialog.Title.FontSize" ) );
        var presentation = Open( new DialogViewWindow( new PresentationDialog( new(), 1 ) ) );
        Assert.True( Classed<Grid>( presentation, "studio-dialog-pair" ).ColumnSpacing == StudioLayout.Number( "PresentationDialog.Pair.ColumnGap" ) && Classed<TextBlock>( presentation, "studio-dialog-title-large" ).FontSize == StudioLayout.Number( "Dialog.LargeTitle.FontSize" ) );
        var style = Open( new DialogViewWindow( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ) );
        Assert.True( Classed<Border>( style, "studio-style-editor-paper-preview" ).Padding == Inset( "StyleEditor.PaperPreview.Padding" ) && Classed<Grid>( style, "studio-dialog-pair" ).ColumnSpacing == StudioLayout.Number( "Dialog.Pair.ColumnGap" ) );
        var cleanup = Open( new DialogViewWindow( new SourceCleanupDialog( source ) ) );
        Assert.True( Classed<Border>( cleanup, "studio-dialog-preview" ).Padding == Inset( "Dialog.ScrollInset" ) && Classed<Grid>( cleanup, "studio-source-cleanup-preview" ).RowSpacing == StudioLayout.Number( "Dialog.PanelGap" ) );
        const string titleKey = "Studio.Layout.Dialog.Title.FontSize";
        try
        {
            Application.Current!.Resources[ titleKey ] = 31d;
            var region = Open( new DialogViewWindow( new PdfRegionDialog( PdfReferenceRegion.Default( new string( 'a', 64 ), 1 ), 1 ) ) );
            Assert.True( Classed<TextBlock>( region, "studio-dialog-title" ).FontSize == 31, "Dialog titles ignored their skin role" );
        }
        finally
        {
            Application.Current!.Resources.Remove( titleKey );
        }
        owner.CloseTestSession();
        return;

        T Open<T>( T dialog ) where T : Window
        {
            Track( dialog ).Show( owner );
            Dispatcher.UIThread.RunJobs();
            return dialog;
        }

        TControl Classed<TControl>( Window dialog, string name ) where TControl : Control => dialog.GetVisualDescendants().OfType<TControl>().First( control => control.Classes.Contains( name ) );

        Thickness Inset( string name ) => StudioLayout.Metric<Thickness>( name );
    }

    [ AvaloniaFact( DisplayName = "Source, insertion and preview dialogs share the dialog shell with right-aligned actions around scrolling fields or a preview" ) ]
    public void SourceInsertionAndPreviewDialogsShareDialogShell()
    {
        const string shellSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Text</p></body></html>";
        ImmutableArray<PageListEntry> pages = [ .. Enumerable.Range( 1, 40 ).Select( page => new PageListEntry( $"{page}", $"text/the-first-critique/part-{page / 8 + 1:00}-of-the-second-edition-with-the-remarks-of-the-editor.xhtml#page-{page}" ) ) ];
        ImmutableArray<ManifestItem> items = [ .. Enumerable.Range( 1, 20 ).Select( item => new ManifestItem( $"chapter-{item}", $"text/the-first-critique/part-{item:00}-of-the-second-edition-with-the-remarks-of-the-editor.xhtml", null, "application/xhtml+xml", item == 1 ? "nav" : "" ) ) ];
        ImmutableArray<FootnoteLabel> notes = [ .. Enumerable.Range( 1, 12 ).Select( note => new FootnoteLabel( $"note-{note}", $"chapter{note:00}.xhtml", $"[{note + 1}]", $"[{note}]", 1 ) ) ];
        var owner = OpenStudio();
        ( string Role, Func<Window> Create )[] cases = [
            ( "tag", () => new DialogViewWindow( new SourceTagDialog( true ) ) ),
            ( "view", () => new DialogViewWindow( new SourceViewDialog( new( 13, 1, false ) ) ) ),
            ( "line", () => new DialogViewWindow( new SourceLineDialog( "chapter.xhtml", [ 20, 30 ], new( 1, 1 ) ) ) ),
            ( "link", () => new DialogViewWindow( new SourceLinkDialog( new( new( false, "" ), [ "chapter.xhtml#a" ], true ) ) ) ),
            ( "page marker", () => new DialogViewWindow( new PageMarkerDialog( new( false, "12", "page-12" ), true ) ) ),
            ( "PDF region", () => new DialogViewWindow( new PdfRegionDialog( PdfReferenceRegion.Default( new string( 'a', 64 ), 1 ), 1 ) ) ),
            ( "language", () => new DialogViewWindow( new LanguageDialog( "chapter.xhtml", SourceLanguage.Describe( shellSource, shellSource.IndexOf( "Text", StringComparison.Ordinal ), shellSource.IndexOf( "Text", StringComparison.Ordinal ) ), true ) ) ),
            ( "image", () => new DialogViewWindow( new SourceImageDialog( StudioDialogs.ImageFilesOf( owner.Storage ), new( new( false, "", "", "", "", "" ), null, [], true ) ) ) ),
            ( "validation profile", () => new DialogViewWindow( new ValidationProfileDialog( new() ) ) ),
            ( "clean HTML", () => new DialogViewWindow( new SourceCleanupDialog( shellSource ) ) ),
            ( "typography", () => new DialogViewWindow( new TypographyDialog( new( shellSource, 0, 0, "en", new() ) ) ) ),
            ( "style editor", () => new DialogViewWindow( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ) ),
            // #63: these five had no size of their own.
            ( "page list", () => new DialogViewWindow( new PageListDialog( new( pages, pages, entries => [ .. entries.Select( entry => new PageListRow( entry, null ) ) ] ) ) ) ),
            ( "manifest", () => new DialogViewWindow( new ManifestDialog( new( "", items ) ) ) ),
            ( "book cover", () => new DialogViewWindow( new BookCoverDialog( new( "images/the-cover-of-the-second-edition-as-the-library-in-riga-had-it-bound-again-in-the-last-century.jpg", [ "images/the-cover-of-the-second-edition-as-the-library-in-riga-had-it-bound-again-in-the-last-century.jpg", "images/the-title-page-of-the-first-edition-with-the-stamp-of-the-library-and-its-shelf-mark.png" ] ) ) ) ),
            ( "footnote numbering", () => new DialogViewWindow( new FootnoteNumberingDialog( _ => new( notes ) ) ) ),
            ( "move elements", () => new DialogViewWindow( new MoveElementsDialog( new( ( _, _ ) => throw new InvalidOperationException() ) ) ) )
        ];

        foreach ( var ( role, create ) in cases )
        {
            var ( dialog, buttons ) = ShownShell( create );
            Assert.True( buttons[ ^ 1 ].IsDefault && buttons[ ^ 2 ].IsCancel,
                role + " does not end with Cancel and its primary action at the right." );
            Assert.True( dialog.GetVisualDescendants().Any( body => body is ScrollViewer or Border && ( ( Control ) body ).Classes.Any( name => name is "studio-dialog-scroll" or "studio-dialog-preview" ) ),
                role + " has neither scrolling fields nor a preview inside the shell." );
            SaveCapture( dialog, "dialog-shell-" + role.Replace( ' ', '-' ) + ".png" );
            dialog.Close();
        }

        // Dialogs with their own set of choices use the same shell: every action is in the right-aligned row.
        ( string Role, Func<Window> Create, int Actions, bool Preview )[] choices = [
            ( "notice", () => new DialogViewWindow( new RibbonNoticeDialog( "Notice", "A command notice." ) ), 1, false ),
            ( "proofing run", () => new DialogViewWindow( new ProofingRunDialog( "chapter.xhtml", 2 ) ), 1, false ),
            ( "recovery", () => new DialogViewWindow( new RecoveryDialog( [ new( "", DateTimeOffset.Now, null, "revision.epub", 2, 1 ) ] ) ), 3, true ),
            ( "history", () => new DialogViewWindow( new HistoryDialog( owner.Session.CaptureHistory( null ) ) ), 3, true ),
            ( "pending drafts", () => new DialogViewWindow( new PendingDraftsDialog( owner.Session.CaptureChanges(), null ) ), 3, true )
        ];
        foreach ( var ( role, create, count, preview ) in choices )
        {
            var ( dialog, buttons ) = ShownShell( create );
            Assert.True( buttons.Length == count
                && dialog.GetVisualDescendants().OfType<Button>().All( button => buttons.Contains( button ) || button.FindAncestorOfType<ListBox>() is not null ),
                role + " keeps an action outside the shell's right-aligned row." );
            Assert.True( dialog.GetVisualDescendants().OfType<Border>().Any( body => body.Classes.Contains( "studio-dialog-preview" ) ) == preview, role + " does not place its list in the shell's preview area." );
            SaveCapture( dialog, "dialog-shell-" + role.Replace( ' ', '-' ) + ".png" );
            dialog.Close();
        }

        owner.CloseTestSession();
        return;

        // Shows a dialog over the window; its shell's action row is right-aligned and holds the returned buttons.
        ( Window Dialog, Button[] Buttons ) ShownShell( Func<Window> create )
        {
            var dialog = Track( create() );
            dialog.Show( owner );
            Dispatcher.UIThread.RunJobs();
            var ( actions, buttons ) = ShellActions( dialog );
            Assert.True( actions.HorizontalAlignment == HorizontalAlignment.Right, dialog.Title + " does not align its actions to the right." );
            // #63: the recovery dialog took three quarters of the screen, the width that a system gives to a window without one, and a
            // long path moved the controls after it out of the narrower window.
            Assert.True( dialog.SizeToContent.HasFlag( SizeToContent.Width ) || !double.IsNaN( dialog.Width ), dialog.Title + " has no width of its own." );
            Assert.DoesNotContain( dialog.GetVisualDescendants().OfType<InputElement>(),
                control => control is Button or TextBox or ComboBox && control.IsEffectivelyVisible
                && control.TranslatePoint( new( control.Bounds.Width, 0 ), dialog ) is { } end && end.X > dialog.ClientSize.Width );
            return ( dialog, buttons );
        }
    }

    [ AvaloniaFact( DisplayName = "PDF toolbar inspector and calibration controls take their geometry from skin roles" ) ]
    public void PdfToolbarInspectorAndCalibrationControlsTakeGeometry()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        studio.UpdateLayout();
        var buttons = studio.Commands[ "pdf-next" ].OfType<Button>().Where( button => button.IsEffectivelyVisible ).ToArray();
        Assert.True( buttons.Length > 0 && buttons.All( button => button.Width == StudioLayout.Number( "Pdf.IconCommand.Size", studio ) && button.Margin == StudioLayout.Metric<Thickness>( "Pdf.Action.Margin", studio ) ),
            "PDF icon commands ignored their skin roles" );
        Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex = ( int ) BottomTool.PdfAlignment;
        studio.UpdateLayout();
        Assert.True( Find<NumericUpDown>( studio, "StudioPdfOffset" ).Width == StudioLayout.Number( "PdfAlignment.Offset.Width", studio ) && Find<ComboBox>( studio, "StudioPdfMarkers" ).MinHeight == StudioLayout.Number( "PdfAlignment.Markers.MinHeight", studio ),
            "PDF calibration controls ignored their skin roles" );
    }

    [ AvaloniaFact( DisplayName = "Find changes palette dock code and icon geometry come from skin roles and the icon manifest" ) ]
    public void ToolGeometryComesFromSkin()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "find" );
        studio.UpdateLayout();
        Assert.True( Find<TextBox>( studio, "StudioFind" ).Width == StudioLayout.Number( "FindPanel.Field.Width", studio ) && Find<Button>( studio, "StudioFindOptions" ).MinHeight == StudioLayout.Number( "FindPanel.Options.MinHeight", studio ) );
        Execute( studio, "view-code" );
        studio.UpdateLayout();
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( editor.Padding == StudioLayout.Metric<Thickness>( "CodeSurface.Padding", studio ), "The code surface ignored its skin padding" );
        var glyph = studio.GetVisualDescendants().OfType<Path>().First( path => path.Classes.Contains( "studio-icon" ) );
        Assert.True( glyph is { Width: 24, StrokeThickness: 1.75 }, "Icon glyphs ignored the icon manifest grid or stroke" );
        var ( palette, row ) = ShowPaletteRow( studio, new CommandMatch( "save", "Save", "File", null, "Unavailable for this test" ) );
        Assert.True( row.Margin == StudioLayout.Metric<Thickness>( "CommandPalette.Row.Margin", palette ) && row.Opacity == StudioLayout.Number( "CommandPalette.Unavailable.Opacity", palette ),
            "Unavailable palette commands ignored their skin roles" );
        palette.Close();
    }

    [ AvaloniaFact( DisplayName = "Shared command geometry and new floating tools use skin metrics without hardcoded constructor sizes" ) ]
    public void CommandGeometryComesFromSkin()
    {
        var studio = OpenStudio();
        var resources = Application.Current!.Resources;
        var keys = new[]
        {
            "Studio.Layout.Command.MinHeight", "Studio.Layout.FloatingToolWindow.Width", "Studio.Layout.FloatingToolWindow.MinWidth"
        };
        try
        {
            resources[ keys[ 0 ] ] = 38d;
            resources[ keys[ 1 ] ] = 1120d;
            resources[ keys[ 2 ] ] = 390d;
            Dispatcher.UIThread.RunJobs();
            var menuSave = studio.Commands[ "save" ].OfType<Button>().Single( button => !button.Classes.Contains( "studio-icon-command" ) );
            Assert.Contains( studio.Commands[ "save" ].OfType<Button>(), button => button.Classes.Contains( "studio-icon-command" ) );
            Execute( studio, "application-menu" );
            Dispatcher.UIThread.RunJobs();
            Assert.True( menuSave is { MinHeight: 38, IsEffectivelyVisible: true }, "The application menu lost the shared command height" );
            var root = new Grid();
            var owner = Track( new Window
            {
                Content = root
            } );
            owner.Show();
            var dock = DockTools( owner, root, ( "find", "Find", new TextBox() ) );
            dock.Float( "find" );
            var floating = dock.FloatingWindow( "find" )!;
            Assert.True( floating is { Width: 1120, MinWidth: 390 } );
            floating.Width = 970;
            floating.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True( floating.ClientSize.Width == 970, "Wait for the native resize before capturing saved tool bounds." );
            dock.Dock( "find", DockRegion.Left );
            resources[ keys[ 1 ] ] = 1180d;
            dock.Float( "find" );
            Assert.True( dock.FloatingWindow( "find" )!.Width == 970, "Saved tool bounds must take priority over new skin defaults." );
            dock.Dock( "find", DockRegion.Left );
            owner.Close();
        }
        finally
        {
            foreach ( var key in keys )
            {
                resources.Remove( key );
            }
        }
    }
}
