using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Ribbon.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    /// <summary>The sample original and revision compared, with the list of their changes.</summary>
    private ( StudioWindow Studio, ListBox List ) OpenSampleChangeList()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        return ( studio, Find<ListBox>( studio, "StudioChanges" ) );
    }

    // Shared by the review filter checks: the number of changes the list shows now. One owner for the lookup, required by the
    // duplicate-code gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static int ListedChangeCount( StudioWindow studio ) => Find<ListBox>( studio, "StudioChanges" ).ItemCount;

    /// <summary>The review state text, whether it has an icon, and the accessible name of the selected change row.</summary>
    private static ( string? State, bool Icon, string? Name ) ReviewStateOfSelectedChange( StudioWindow studio )
    {
        studio.UpdateLayout();
        var list = Find<ListBox>( studio, "StudioChanges" );
        var item = list.ContainerFromItem( list.SelectedItem! ) ?? throw new InvalidOperationException( "The selected change has no row" );
        var state = item.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-change-review-state" ) );
        var card = item.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-change-card" ) );
        return ( state.Children.OfType<TextBlock>().Single().Text, state.Children.OfType<Viewbox>().Any(), AutomationProperties.GetName( card ) );
    }

    [ AvaloniaFact( DisplayName = "Visual differences decorate precise text without serializing review markup" ) ]
    public void VisualDifferencesLeaveNoMarkup()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        var source = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        var runs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( t => t.Inlines!.OfType<Run>() ).ToArray();
        Assert.Contains( runs, r => r.Text?.Contains( "eror" ) == true && r.TextDecorations == TextDecorations.Strikethrough );
        Assert.Contains( runs, r => r.Text?.Contains( "error" ) == true && r.TextDecorations == TextDecorations.Underline );
        Assert.True( studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == source && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Correction fields always refer to the same selected change" ) ]
    public void CorrectionFieldsAlwaysReferToSameSelectedChange()
    {
        var ( studio, list ) = OpenSampleChangeList();
        foreach ( var change in list.Items.OfType<TextChange>().ToArray() )
        {
            list.SelectedItem = change;
            Dispatcher.UIThread.RunJobs();
            var before = Find<TextBox>( studio, "StudioBeforeChange" );
            var after = Find<TextBox>( studio, "StudioAfterChange" );
            Assert.True( before.IsReadOnly && before.Text == change.BeforeText && !after.IsReadOnly && after.Text == change.AfterText );
        }
    }

    [ AvaloniaFact( DisplayName = "Reviewed toggles back to pending without editing either book" ) ]
    public void ReviewedTogglesBackToPendingWithoutEditingEitherBook()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        var allCount = ListedChangeCount( studio );
        var selected = ( TextChange ) Find<ListBox>( studio, "StudioChanges" ).SelectedItem!;
        var before = studio.Session.Project.Before!.GetDocumentSource( "original.html" );
        var after = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        var pending = ReviewStateOfSelectedChange( studio );
        Assert.True( pending.State == ReviewText.ChangePendingState && !pending.Icon && pending.Name!.Contains( ReviewText.ChangePendingState ), "A pending change shows its state only by color" );
        Execute( studio, "reviewed" );
        Assert.Contains( selected.Fingerprint, studio.Session.Project.Reviewed );
        var marked = ReviewStateOfSelectedChange( studio );
        Assert.True( marked.State == ReviewText.ChangeReviewedState && marked.Icon && marked.Name!.Contains( ReviewText.ChangeReviewedState ), "A reviewed change lost its text and icon" );
        Assert.True( Find<TextBlock>( studio, "StudioReviewProgressLabel" ).Text == $"1 of {allCount} reviewed" );
        SelectReviewFilter( studio, 1 );
        Assert.True( ListedChangeCount( studio ) == allCount - 1 );
        Assert.True( Find<TextBlock>( studio, "StudioChangeCount" ).Text == $"{allCount - 1} of {allCount} changes" );
        SelectReviewFilter( studio, 2 );
        Assert.Equal( 1, ListedChangeCount( studio ) );
        Execute( studio, "reviewed" );
        Assert.DoesNotContain( selected.Fingerprint, studio.Session.Project.Reviewed );
        Assert.True( studio.Session.Project.Before.GetDocumentSource( "original.html" ) == before );
        Assert.True( studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == after && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Change kinds, Accept, Restore and review states carry an icon shape or text in addition to color" ) ]
    public void ReviewStatesCarryMoreThanColor()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        studio.UpdateLayout();
        var list = Find<ListBox>( studio, "StudioChanges" );
        foreach ( var card in list.GetVisualDescendants().OfType<Border>().Where( border => border.Classes.Contains( "studio-change-card" ) ) )
        {
            var kind = card.GetVisualDescendants().OfType<TextBlock>().First().Text ?? "";
            Assert.True( card.GetVisualDescendants().OfType<Viewbox>().Any() && Enum.GetValues<ChangeKind>().Any( value => kind.Contains( ChangesPanel.KindLabel( value ), StringComparison.Ordinal ) ),
                "A change row shows its kind only by color" );
        }

        foreach ( var command in new[] { "accept", "restore", "reviewed" } )
        {
            foreach ( var button in studio.Commands[ command ].OfType<Button>() )
            {
                Assert.True( button.GetVisualDescendants().OfType<Viewbox>().Any() && !string.IsNullOrEmpty( AutomationProperties.GetName( button ) ),
                    $"{command} relies on color without an icon and a name" );
            }
        }
    }

    [ AvaloniaFact( DisplayName = "Apply and next is atomic and an invalid draft keeps the current change" ) ]
    public void ApplyAndNextIsAtomic()
    {
        var ( studio, list ) = OpenSampleChangeList();
        var count = list.ItemCount;
        var selected = ( TextChange ) list.SelectedItem!;
        Find<TextBox>( studio, "StudioAfterChange" ).Text = selected.BeforeText;
        Execute( studio, "apply-next" );
        Assert.True( list.ItemCount == count - 1 && list.SelectedIndex == 0 && studio.Session.CanUndo );
        var next = ( TextChange ) list.SelectedItem!;
        var book = studio.Session.Project.After!;
        AppendToDraft( studio, "book.xhtml", "<broken>" );
        Find<TextBox>( studio, "StudioAfterChange" ).Text = "should not be applied";
        Execute( studio, "apply-next" );
        Assert.True( ReferenceEquals( book, studio.Session.Project.After ) && ReferenceEquals( list.SelectedItem, next ) );
        Assert.True( Find<TextBlock>( studio, "StudioStatus" ).Text!.Contains( "draft", StringComparison.OrdinalIgnoreCase ) );
    }

    [ AvaloniaFact( DisplayName = "Split refreshes valid source and keeps caret and invalid drafts intact" ) ]
    public void SplitRefreshesValidSource()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-split" );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.CaretOffset = 7;
        var offset = source.Text.IndexOf( "OCR error", StringComparison.Ordinal );
        source.Document.Replace( offset, "OCR error".Length, "linked preview" );
        Pump( studio.WhenIdleAsync() );
        studio.UpdateLayout();
        Assert.True( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && source.CaretOffset == 7 );
        var visible = string.Concat( studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( t => t.Inlines!.OfType<Run>() ).Select( r => r.Text ) );
        Assert.Contains( "linked preview", visible, StringComparison.Ordinal );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var lastValid = buffer.ValidPreview;
        source.Text = "<html><broken>";
        Pump( studio.WhenIdleAsync() );
        studio.UpdateLayout();
        Assert.True( buffer is { Draft: "<html><broken>", Error: not null } && buffer.ValidPreview == lastValid );
        // #654: the split surface names the invalid draft and keeps its last valid preview.
        var warning = UiText.Format( DocumentSurfacesText.DesignShowsLastValidXHTMLInvalidCode, buffer.Path );
        Assert.Contains( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == warning );
        Assert.Contains( "OCR error", studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ), StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Linked Split resizes by keyboard and mouse without replacing its shared editor or draft" ) ]
    public void LinkedSplitResizesByKeyboard()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-split" );
        studio.UpdateLayout();
        var split = LinkedSplit( studio );
        var divider = split.Children.OfType<GridSplitter>().Single();
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        source.Text = source.Text.Replace( "OCR error", "Resize draft" );
        source.Select( 12, 7 );
        source.CaretOffset = 19;
        var draft = buffer.Draft;
        var start = split.ColumnDefinitions[ 0 ].ActualWidth;
        divider.Focus();
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        studio.UpdateLayout();
        Assert.True( split.ColumnDefinitions[ 0 ].ActualWidth > start + 10 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio > .5 );
        var point = divider.TranslatePoint( new Point( 2, divider.Bounds.Height / 2 ), studio )!.Value;
        studio.MouseDown( point, MouseButton.Left );
        studio.MouseMove( point + new Vector( - 36, 0 ) );
        studio.MouseUp( point + new Vector( - 36, 0 ), MouseButton.Left );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Assert.True( split.ColumnDefinitions[ 0 ].ActualWidth < start && buffer.Draft == draft && source is { SelectionLength: 7, CaretOffset: 19 } );
        Assert.True( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && ReferenceEquals( buffer, studio.Session.Open( BookSide.Revision, "book.xhtml" ) ) );
        divider.Focus();
        KeyStroke( studio, Key.Home, RawInputModifiers.None, PhysicalKey.Home, null );
        studio.UpdateLayout();
        Assert.True( Math.Abs( split.ColumnDefinitions[ 0 ].ActualWidth - split.ColumnDefinitions[ 2 ].ActualWidth ) < 2 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .5 );
        Assert.Contains( "Left/Right", AutomationProperties.GetHelpText( divider ), StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Linked Split edits both views in one buffer and restores its divider from the project" ) ]
    public void LinkedSplitEditsBothViewsInOneBuffer()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio = .64;
        Execute( studio, "view-split" );
        studio.UpdateLayout();
        var split = LinkedSplit( studio );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var original = buffer.Draft;
        var designEdit = split.GetVisualDescendants().OfType<TextBox>().First( t => t.Text?.Contains( "OCR error" ) == true );
        var paragraph = ( ( Grid ) designEdit.Parent! ).Children.OfType<SelectableTextBlock>().Single();
        var point = paragraph.TranslatePoint( new Point( 8, 8 ), studio )!.Value;
        for ( var click = 0; click < 2; click ++ )
        {
            studio.MouseDown( point, MouseButton.Left );
            studio.MouseUp( point, MouseButton.Left );
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True( designEdit is { IsVisible: true, IsKeyboardFocusWithin: true }, "Double-click did not activate the Split Design editor" );
        designEdit.Text = designEdit.Text!.Replace( "OCR error", "Design in Split" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( buffer.Modified && source.Text == buffer.Draft && source.Text.Contains( "Design in Split" ) && studio.Session.Buffers.Count( b => b is { Side: BookSide.Revision, Path: "book.xhtml" } ) == 1 );
        source.Text = source.Text.Replace( "Design in Split", "Source in Split" );
        Pump( studio.WhenIdleAsync() );
        studio.UpdateLayout();
        Assert.True( split.GetVisualDescendants().OfType<TextBox>().Any( t => t.Text?.Contains( "Source in Split" ) == true ) && buffer.Draft == source.Text );
        var path = Path.Combine( TempDirectory, "linked-split.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == original && !buffer.Modified );
        Execute( studio, "redo" );
        Assert.Contains( "Source in Split", buffer.Draft, StringComparison.Ordinal );
        Pump( studio.LoadProjectLiveAsync( path ) );
        studio.UpdateLayout();
        split = LinkedSplit( studio );
        Assert.True( studio.State.Editor == EditorView.Split && Math.Abs( split.ColumnDefinitions[ 0 ].ActualWidth / ( split.ColumnDefinitions[ 0 ].ActualWidth + split.ColumnDefinitions[ 2 ].ActualWidth ) - .64 ) < .01 );
        Assert.Contains( "Source in Split", studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text, StringComparison.Ordinal );
        SaveCapture( studio, "linked-split.png" );
        Pump( studio.LoadBookAsync( BookSide.Original, Sample( "revision.epub" ) ) );
        Execute( studio, "view-split" );
        studio.UpdateLayout();
        var originalSplit = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) && g.Tag is DocumentLocation { Side: BookSide.Original } );
        Assert.True( studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ].IsReadOnly && !originalSplit.GetVisualDescendants().OfType<TextBox>().Any( t => t.AcceptsReturn ) );
    }

    [ AvaloniaFact( DisplayName = "Responsive workspace gives documents room without recreating the editor or losing pane sizes" ) ]
    public void ResponsiveWorkspaceKeepsEditor()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        studio.Body.ColumnDefinitions[ 0 ].Width = new( 286 );
        studio.Body.ColumnDefinitions[ 4 ].Width = new( 230 );
        studio.UpdateLayout();
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        editor.Text = editor.Text.Replace( "OCR error", "Narrow draft" );
        editor.Select( 10, 8 );
        editor.CaretOffset = 18;
        var draft = buffer.Draft;
        var version = studio.Session.ChangeVersion;
        ResizeStudio( studio, 1220 );
        Assert.True( studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && studio.DocumentHost.Bounds.Width > 900 );
        ResizeStudio( studio, 980 );
        Assert.True( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && studio.DocumentHost.Bounds.Width > 950 );
        Assert.True( studio.Body.ColumnDefinitions[ 1 ].Width.Value == 0 && studio.Body.ColumnDefinitions[ 3 ].Width.Value == 0 );
        Assert.True( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor is { SelectionLength: 8, CaretOffset: 18 } && buffer.Draft == draft && studio.Session.ChangeVersion == version );
        ResizeStudio( studio, 1480 );
        Assert.True( studio.LeftHost.IsVisible && studio.InspectorHost.IsVisible && studio.Body.ColumnDefinitions[ 0 ].Width.Value == 286 && studio.Body.ColumnDefinitions[ 4 ].Width.Value == 230 );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) && buffer.Modified );
    }

    [ AvaloniaFact( DisplayName = "Responsive workspace panels remain reachable from the View ribbon and retain explicit visibility in the project" ) ]
    public void ResponsiveWorkspacePanelsRemainReachableFromViewRibbon()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ResizeStudio( studio, 980 );
        Assert.True( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible );
        ClickCommandButton( studio, "toggle-panel:book", StudioRibbonTab.View );
        Assert.True( studio.LeftHost.IsVisible && studio.State.NavigatorPinned && Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex == 1 );
        var path = Path.Combine( TempDirectory, "responsive-panels.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        ClickCommandButton( studio, "toggle-panel:inspector", StudioRibbonTab.View );
        Assert.True( studio.InspectorHost.IsVisible && studio.State.InspectorPinned );
        studio.Commands[ "auto-panels" ].OfType<MenuItem>().First().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Assert.True( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && studio is { State: { NavigatorPinned: false, InspectorPinned: false }, DocumentHost.Bounds.Width: > 950 } );
        Pump( studio.LoadProjectLiveAsync( path ) );
        studio.UpdateLayout();
        Assert.True( studio.LeftHost.IsVisible && studio.State.NavigatorPinned && !studio.InspectorHost.IsVisible );
        Execute( studio, "auto-panels" );
    }

    [ AvaloniaFact( DisplayName = "Responsive workspace keeps three full sources usable at the minimum window width" ) ]
    public void ResponsiveWorkspaceKeepsThreeFullSourcesUsable()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        var pdf = studio.Session.Project.PdfContent;
        ResizeStudio( studio, 980 );
        var sources = ( Grid ) studio.EditorHost.Content!;
        Assert.True( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && sources.ColumnDefinitions.Count == 5 );
        Assert.True( new[] { 0, 2, 4 }.All( i => sources.ColumnDefinitions[ i ].ActualWidth > 300 ) );
        Assert.True( studio.Session.Project.PdfContent.SequenceEqual( pdf ) && !studio.Session.HasDrafts );
        SaveCapture( studio, "narrow-three-way.png" );
    }

    [ AvaloniaFact( DisplayName = "Normal startup opens a single EPUB from the editor and keeps its draft when entering Compare" ) ]
    public void NormalStartupOpensSingleEpubFromEditor()
    {
        var studio = Track( ( StudioWindow ) App.CreateMainWindow( [], Scripted ) );
        studio.Show();
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio is { Mockup: false, State: { Mode: WorkMode.Edit, RibbonTab: StudioRibbonTab.Home } } );
        Assert.True( studio.State.ActiveSide == BookSide.Revision && !Find<TabItem>( studio, "StudioCorrectionTab" ).IsVisible );
        var open = studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Tag, "open-revision" ) );
        var picked = false;
        studio.Files.Pick = ( title, patterns ) =>
        {
            picked = title == ShellText.OpenEpub && patterns.SequenceEqual( new[] { "*.epub" } );
            return Task.FromResult<string?>( Path.Combine( RepositoryRoot, "samples", "revision.epub" ) );
        };
        open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Assert.True( picked && studio.Session.Project.After is not null && studio.Session.Project.Before is null );
        Assert.True( studio.State is { Mode: WorkMode.Edit, ActivePath: "book.xhtml" } );

        Execute( studio, "view-code" );
        var buffer = WriteDraft( studio, "book.xhtml", "<invalid" );
        Execute( studio, "two-way" );
        Assert.True( studio.State is { Mode: WorkMode.Compare, RibbonTab: StudioRibbonTab.Compare, ThreeWay: false } );
        studio.Answers.Unsaved = () => throw new InvalidOperationException( "Attaching the first reference tried to discard the editable book's draft." );
        Pump( studio.OpenBookFromPathAsync( BookSide.Original, Path.Combine( RepositoryRoot, "samples", "original.html" ) ) );
        Assert.True( studio.Session.Project.Before is not null && ReferenceEquals( buffer, studio.Session.FindBuffer( BookSide.Revision, buffer.Path ) ) );
        Execute( studio, "three-way", "mode-edit" );
        Assert.True( studio.State is { Mode: WorkMode.Edit, RibbonTab: StudioRibbonTab.Home } && buffer is { Draft: "<invalid", Modified: true } );
    }

    [ AvaloniaFact( DisplayName = "Demo opens its editable EPUB with the OCR sources available on Compare" ) ]
    public void DemoOpensEditableEpubWithOcrSourcesAvailable()
    {
        var demo = StartupDemo();
        Assert.True( demo is { Mockup: false, Session.Project: { Before: not null, After: not null } } );
        Assert.True( demo.State is { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision, RibbonTab: StudioRibbonTab.Home } );
        Assert.False( demo.Session.Project.PdfContent.IsDefaultOrEmpty );
        Execute( demo, "three-way" );
        Assert.True( Find<ListBox>( demo, "StudioChanges" ).ItemCount > 0 );
    }

    [ AvaloniaFact( DisplayName = "New workspace Cancel preserves a dirty document and Discard closes it" ) ]
    public void NewWorkspaceCancelPreservesDirtyDocument()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var draft = AppendToDraft( studio, "book.xhtml", "<!--unsaved-->" );
        studio.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Cancel );
        studio.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.IsVisible && draft.Modified );
        studio.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Discard );
        studio.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio is { IsVisible: false, Session.HasDrafts: false } );
    }

    [ AvaloniaFact( DisplayName = "Code context disables page and ruler commands without altering the document" ) ]
    public void CodeDisablesPageCommands()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        Assert.True( CommandControlsDisabled( studio, "pages" ) && CommandControlsDisabled( studio, "ruler" ) );
        var flow = studio.State.Flow;
        Execute( studio, "pages" );
        Assert.True( studio.State.Flow == flow && Find<TextBlock>( studio, "StudioStatus" ).Text!.Contains( "continuous" ) );
        Execute( studio, "view-design" );
        Assert.True( CommandControlsEnabled( studio, "pages" ) && CommandControlsEnabled( studio, "ruler" ) );
        Assert.False( studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Three-way workspace renders a full PDF pane with independent controls" ) ]
    public void ThreeWayWorkspaceRendersFullPdfPane()
    {
        var studio = StartupDemo();
        Assert.True( studio.PdfPages.Scan.PageCount > 0 );
        SaveLaidOutCapture( studio, "live-compare.png" );
        var pdf = studio.Session.Project.PdfContent;
        Execute( studio, "three-way" );
        studio.UpdateLayout();
        Assert.True( studio.State.ThreeWay && ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 5 && !studio.InspectorHost.IsVisible );
        Assert.Contains( studio.EditorHost.GetVisualDescendants().OfType<Image>(), i => i.Source is not null && i.Bounds.Width > 100 );
        var headers = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Select( t => t.Text ).ToArray();
        Assert.True( headers.Contains( "ORIGINAL PDF" ) && headers.Contains( studio.Session.Project.Before!.IsEpub ? DocumentSurfacesText.OriginalEpubSourceHeader : DocumentSurfacesText.OriginalOcrSourceHeader ) && headers.Contains( DocumentSurfacesText.CurrentEpubSourceHeader ) );
        SaveCapture( studio, "live-three-way.png" );
        var currentPage = studio.Session.Project.PdfPage;
        var zoom = studio.State.PdfView.Zoom;
        ClickCommandButton( studio, "pdf-zoom-in" );
        Assert.True( studio.Session.Project.PdfPage == currentPage && studio.Session.Project.PdfContent.SequenceEqual( pdf ) );
        // Issue #604 (commands no test named): zoom out steps the scan back without changing its page or bytes.
        var zoomedIn = studio.State.PdfView.Zoom;
        ClickCommandButton( studio, "pdf-zoom-out" );
        Assert.True( zoomedIn > zoom && studio.State.PdfView.Zoom < zoomedIn && studio.Session.Project.PdfPage == currentPage && studio.Session.Project.PdfContent.SequenceEqual( pdf ),
            $"PDF zoom did not step in and out: {zoom} → {zoomedIn} → {studio.State.PdfView.Zoom}" );
        ClickCommandButton( studio, "pdf-zoom-in" );
        studio.PdfPages.ActivatePdfSource();
        var editor = studio.State.Editor;
        Execute( studio, "view-code" );
        Assert.True( studio.State.Editor == editor && studio.Commands[ "view-code" ].All( c => !c.IsVisible ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Assert.True( studio.Commands[ "view-code" ].All( c => c.IsVisible ) );
        Execute( studio, "two-way" );
        Assert.True( ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 3 && studio.InspectorHost.IsVisible );
    }

    [ AvaloniaFact( DisplayName = "PDF alignment follows page markers, offsets and calibrated anchors" ) ]
    public void PdfAlignmentFollowsPageMarkers()
    {
        var studio = StartupDemo();
        Assert.Equal( 2, studio.Session.Project.PdfPage );
        studio.Session.Project.PageMapping.Offset = 1;
        Pump( studio.PdfPages.FollowLivePdfAsync() );
        Assert.Equal( 3, studio.Session.Project.PdfPage );
        studio.State.FollowPdf = false;
        Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 1;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "set-anchor" );
        Assert.True( studio.Session.Project.PageMapping.Anchors.Count == 1 && studio.Session.Project.PdfPage == 1 );
        studio.State.FollowPdf = true;
        Pump( studio.PdfPages.FollowLivePdfAsync() );
        Assert.Equal( 1, studio.Session.Project.PdfPage );
        Execute( studio, "reset-anchors" );
        Assert.True( studio.Session.Project.PageMapping.Offset == 1 && studio.Session.Project.PdfPage == 3 );
    }

    // Introduced by 4704d2c3 "Implement PDF-05 page mapping and explicit source calibration": a nonnumeric printed
    // page stays unresolved until explicit calibration. Issue #503 (TD-56): the roman-labelled books come from
    // LoadRomanBooks, which OpenRomanBooks also uses, so renaming the repository root member to RepositoryRoot
    // leaves no copied block.
    [ AvaloniaFact( DisplayName = "Nonnumeric source pages remain unresolved until explicit calibration" ) ]
    public void NonnumericSourcePagesRemainUnresolved()
    {
        var studio = OpenStudio();
        LoadRomanBooks( studio );
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
        Assert.Contains( "calibration required", Find<TextBlock>( studio, "StudioPdfMapping" ).Text, StringComparison.Ordinal );
        Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 2;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "set-anchor" );
        Assert.True( studio.Session.Project.PdfPage == 2 && Find<TextBlock>( studio, "StudioPdfMapping" ).Text!.Contains( "calibrated" ) );
    }

    [ AvaloniaFact( DisplayName = "PDF page controls navigate and fit the source without changing its bytes" ) ]
    public void PdfPageControlsNavigateAndFit()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        studio.UpdateLayout();
        var bytes = studio.Session.Project.PdfContent;
        var page = studio.Session.Project.PdfPage;
        Execute( studio, "pdf-next" );
        Assert.True( studio.Session.Project.PdfPage == Math.Min( page + 1, studio.PdfPages.Scan.PageCount ) );
        Execute( studio, "pdf-previous" );
        Assert.True( studio.Session.Project.PdfPage == page );
        Execute( studio, "pdf-fit-page" );
        studio.UpdateLayout();
        var image = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( i => i.Source is not null );
        var viewport = image.GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.True( image.Bounds.Width <= viewport.Bounds.Width && image.Bounds.Height <= viewport.Bounds.Height );
        Assert.True( bytes.SequenceEqual( studio.Session.Project.PdfContent ) );
    }

    [ AvaloniaFact( DisplayName = "PDF follow is optional and invalid mappings do not move to an invented page" ) ]
    public void PdfFollowInventsNoPage()
    {
        var studio = StartupDemo();
        var originalPage = studio.Session.Project.PdfPage;
        Find<CheckBox>( studio, "StudioPdfFollow" ).IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        var changes = Find<ListBox>( studio, "StudioChanges" );
        changes.SelectedIndex = changes.ItemCount - 1;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.Session.Project.PdfPage == originalPage && !studio.State.FollowPdf );
        Find<NumericUpDown>( studio, "StudioPdfOffset" ).Value = - 99;
        Dispatcher.UIThread.RunJobs();
        Find<CheckBox>( studio, "StudioPdfFollow" ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.Session.Project.PdfPage == originalPage );
        Assert.Contains( "calibration required", Find<TextBlock>( studio, "StudioPdfMapping" ).Text, StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Word-style dialog validates CSS, previews it and commits through the actual ribbon" ) ]
    public void WordStyleDialogValidatesCss()
    {
        var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
        StyleEditorDialog editor = new( style );
        var dialog = new DialogViewWindow( editor );
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        Find<TextBox>( dialog, "Style-font-size" ).Text = "18pt";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( "18pt", editor.Candidate?.Properties[ "font-size" ] );
        Assert.Contains( "font-size: 18pt;", Find<TextBox>( dialog, "StyleCssPreview" ).Text, StringComparison.Ordinal );
        Find<TextBox>( dialog, "Style-color" ).Text = "red; background:url(x)";
        Dispatcher.UIThread.RunJobs();
        Assert.True( editor.Candidate is null && !Find<Button>( dialog, "StyleApply" ).IsEnabled );
        Find<TextBox>( dialog, "Style-color" ).Text = "#33445580";
        Dispatcher.UIThread.RunJobs();
        Assert.True( ( ( ISolidColorBrush ) Find<TextBlock>( dialog, "StyleVisualPreview" ).Foreground! ).Color == Color.FromArgb( 128, 51, 68, 85 ),
            "CSS RGBA color preview used native ARGB ordering" );
        Find<TextBox>( dialog, "Style-color" ).Text = "#445566";
        Dispatcher.UIThread.RunJobs();
        var chosen = editor.Candidate;
        Assert.True( editor.Candidate is not null );
        SaveCapture( dialog, "modify-style.png" );
        dialog.Close();
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.DialogAnswers.Style = _ => Task.FromResult( chosen );
        var definitions = OpenRibbonGroup( SelectRibbonPage( studio, StudioRibbonTab.Styles ), UiText.RibbonDefinitions );
        var modify = definitions.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Tag, "modify-style" ) );
        modify.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        PumpCommand( studio );
        Assert.Equal( "18pt", BookStyles.Catalog( studio.Session.Project.After! ).Single( s => s.Id == "body" ).Properties[ "font-size" ] );
        studio.UpdateLayout();
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } homeCaptures )
        {
            studio.CaptureRenderedFrame()?.Save( Path.Combine( homeCaptures, "home-styles.png" ), PngBitmapEncoderOptions.Default );
        }
    }

    [ AvaloniaFact( DisplayName = "Named style gallery, editor and inspector share CSS presentation and caption-independent choices" ) ]
    public void StyleGalleryAndInspectorShareChoices()
    {
        var heavy = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
        heavy.Properties[ CssProperties.FontWeight ] = "700";
        heavy.Properties[ CssProperties.FontStyle ] = "oblique";
        StyleEditorDialog editor = new( heavy );
        var dialog = new DialogViewWindow( editor );
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var preview = Find<TextBlock>( dialog, "StyleVisualPreview" );
        Assert.True( preview is { FontWeight: FontWeight.Bold, FontStyle: FontStyle.Italic }, "Editor preview ignored numeric weight or oblique slant" );
        var tag = Find<ComboBox>( dialog, "StyleTag" );
        Assert.True( tag.SelectedItem?.ToString() == HtmlTags.Paragraph && tag.Items[ 0 ]?.ToString() == FormattingText.KeepExistingTag );
        Assert.True( tag.Items.Skip( 1 ).Select( item => item?.ToString() ).SequenceEqual( HtmlGrammar.StyleBlocks ), "Tag choices diverged from the validated style blocks" );
        tag.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True( editor.Candidate is { Tag: null } );
        var slant = dialog.GetVisualDescendants().OfType<ComboBox>().Single( box => box.Items.Any( item => item?.ToString() == "oblique" ) );
        Assert.True( slant.SelectedItem?.ToString() == "oblique" && slant.Items[ 0 ]?.ToString() == FormattingText.Inherit );
        slant.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True( Find<TextBox>( dialog, "Style-" + CssProperties.FontStyle ).Text == "" && editor.Candidate is { } inherited && !inherited.Properties.ContainsKey( CssProperties.FontStyle ),
            "The inherit choice did not remove the declaration" );
        dialog.Close();

        var studio = OpenRevision( Sample( "revision.epub" ) );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, 1 );
        Dispatcher.UIThread.RunJobs();
        Assert.EndsWith( FormattingText.NoNamedClassSuffix, Find<TextBlock>( studio, "StudioParagraphSelection" ).Text, StringComparison.Ordinal );
        Assert.True( Find<TextBlock>( studio, "StudioParagraphFont" ).Text == ControlsText.Inherited && Find<TextBlock>( studio, "StudioParagraphSpacing" ).Text == "1.5" );
        studio.DialogAnswers.Style = _ => Task.FromResult<NamedStyle?>( heavy );
        Execute( studio, "modify-style" );
        SelectRibbonPage( studio, StudioRibbonTab.Styles );
        var registered = studio.Commands[ "select-style:" + BookStyles.BodyId ].OfType<Button>().ToArray();
        var gallery = ( ( Control ) Find<ContentControl>( studio, "StudioStyleGallery" ).Content! ).GetLogicalDescendants().ToHashSet();
        var quick = ( ( Control ) Find<ContentControl>( studio, "StudioQuickStyleGallery" ).Content! ).GetLogicalDescendants().ToHashSet();
        var panel = studio.StylesPanelList.GetLogicalDescendants().ToHashSet();
        var cards = registered.Where( gallery.Contains ).ToArray();
        Assert.True( cards.Length == 1 && registered.Count( quick.Contains ) == 1 && registered.Count( panel.Contains ) == 1 && registered.All( card => gallery.Contains( card ) || quick.Contains( card ) || panel.Contains( card ) ),
            "Replaced gallery or Styles panel controls stayed registered as commands" );
        Assert.True( cards.All( card => ( ( StackPanel ) card.Content! ).Children.OfType<TextBlock>().First() is { FontWeight: FontWeight.Bold, FontStyle: FontStyle.Italic } ),
            "Gallery specimen ignored numeric weight or oblique slant" );
        studio.UpdateLayout();
        var viewport = cards[ 0 ].FindAncestorOfType<ScrollViewer>()!;
        Assert.True( cards[ 0 ].Bounds.Width == StudioLayout.Number( "StyleGallery.Card.Width", studio ) && viewport.Bounds.Width == StudioLayout.Number( "StyleGallery.Viewport.Width", studio ),
            "Style gallery geometry did not come from the theme" );
        Execute( studio, "select-style:" + BookStyles.BodyId );
        Assert.False( Find<TextBlock>( studio, "StudioParagraphSelection" ).Text!.Contains( FormattingText.NoNamedClassSuffix, StringComparison.Ordinal ) );
        Assert.True( Find<TextBlock>( studio, "StudioParagraphFont" ).Text == heavy.Properties[ CssProperties.FontFamily ] );
        NamedStyle? offered = null;
        studio.DialogAnswers.Style = style =>
        {
            offered = style;
            return Task.FromResult<NamedStyle?>( null );
        };
        Execute( studio, "new-style" );
        Assert.True( offered is { } created && created.Name == FormattingText.NewStyle && created.Tag == HtmlTags.Paragraph && BookStyles.Catalog( studio.Session.Project.After! ).All( existing => existing.Id != created.Id && existing.ClassName != created.ClassName ),
            "New style did not start from a unique localized managed copy" );
    }

    [ AvaloniaFact( DisplayName = "Design and Code paragraph selection apply semantic styles through the Styles gallery" ) ]
    public void DesignAndCodeParagraphSelectionApplySemanticStyles()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.UpdateLayout();
        var paragraph = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 );
        var point = paragraph.TranslatePoint( new Point( 8, 8 ), studio )!.Value;
        ClickAt( studio, point );
        Assert.True( studio.StyleSelection is { Side: BookSide.Revision, Index: 1 }, "Design click did not select its paragraph: " + studio.StyleSelection + " at " + point + " bounds " + paragraph.Bounds );
        SelectRibbonPage( studio, StudioRibbonTab.Styles );
        Assert.True( StyleGalleryCard( studio, "heading-2" ).IsEnabled );
        ClickStyleGalleryCard( studio, "heading-2" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Assert.Contains( "bp-heading-2", buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( "h2", Find<TextBlock>( studio, "StudioParagraphTag" ).Text );
        var styled = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 );
        Assert.True( styled is { FontSize: > 18, FontWeight: FontWeight.Bold }, "Design did not render the saved CSS style" );
        SaveLaidOutCapture( studio, "live-home.png" );
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Focus();
        editor.CaretOffset = editor.Text.IndexOf( "judgement", StringComparison.Ordinal ) + 3;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.StyleSelection is { Index: 1 }, "Code caret did not select its containing paragraph" );
        Execute( studio, "select-style:quote" );
        Assert.True( buffer.Draft.Contains( "<blockquote" ) && buffer.Draft.Contains( "bp-quote" ) );
        Assert.DoesNotContain( "bp-heading-2", buffer.Draft, StringComparison.Ordinal );
        var after = studio.Session.Project.After;
        studio.PdfPages.ActivatePdfSource();
        Execute( studio, "select-style:body" );
        Assert.True( ReferenceEquals( after, studio.Session.Project.After ) );
    }

    [ AvaloniaFact( DisplayName = "Document paper and ink switch independently of the app theme without changing EPUB or PDF" ) ]
    public void DocumentPaperAndInkSwitchIndependentlyOfAppTheme()
    {
        var studio = StartupDemo();
        Execute( studio, "mode-edit" );
        var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
        style.Properties[ "color" ] = "#334455";
        style.Properties[ "background-color" ] = "#fff3cc";
        Pump( studio.Session.ModifyStyleAsync( style ) );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, 1 );
        Execute( studio, "select-style:body" );
        var resources = studio.Session.Project.After!.Resources.ToDictionary( p => p.Key, p => p.Value.ToArray() );
        var original = studio.Session.Project.Before!.OriginalContent.ToArray();
        var pdf = studio.Session.Project.PdfContent;
        var source = buffer.Draft;
        var dirty = studio.Session.Dirty;
        var canUndo = studio.Session.CanUndo;

        Execute( studio, "theme-dark" );
        studio.UpdateLayout();
        Assert.True( StudioThemes.IsDark( studio.ActualThemeVariant ) && studio.FindControl<TextBlock>( "StudioAppearanceStatus" ) is null );
        PaperShows( Colors.White, "#334455", "dark-light-paper.png" );
        Execute( studio, "paper-theme" );
        studio.UpdateLayout();
        Assert.True( studio.State.DarkPaper );
        PaperShows( Color.Parse( "#1F242C" ), "#E4E8EF", "dark-dark-paper.png" );
        Execute( studio, "theme-light" );
        Assert.True( studio.State.DarkPaper );
        Execute( studio, "paper-theme" );
        Assert.False( studio.State.DarkPaper );
        Assert.True( source == buffer.Draft && studio.Session.Dirty == dirty && studio.Session.CanUndo == canUndo );
        Assert.True( resources.All( p => studio.Session.Project.After.Resources[ p.Key ].SequenceEqual( p.Value ) ) && resources.Count == studio.Session.Project.After.Resources.Count );
        Assert.True( studio.Session.Project.Before.OriginalContent.SequenceEqual( original ) && studio.Session.Project.PdfContent.SequenceEqual( pdf ) );
        return;

        void PaperShows( Color paper, string text, string capture )
        {
            Assert.True( ( ( ISolidColorBrush ) studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().Paper! ).Color == paper );
            Assert.True( ( ( ISolidColorBrush ) studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 ).Foreground! ).Color == Color.Parse( text ) );
            SaveCapture( studio, capture );
        }
    }

    // Introduced by 346ebd8c "Implement MODE-10 versioned project workspace persistence": a reopened project
    // restores the editor mode, context, selection and ribbon preferences. Issue #503 (TD-56): the save and the
    // second-window restore call RestoreInSecondWindow, so renaming the temp folder member to TempDirectory leaves
    // no copied block.
    [ AvaloniaFact( DisplayName = "Opening a project restores editor mode, context, selection and ribbon preferences" ) ]
    public void OpeningProjectRestoresEditorMode()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.State.Flow = DocumentFlow.Continuous;
        studio.State.Scope = BookViewScope.CurrentHtml;
        studio.State.DarkPaper = true;
        studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SourceFontSize = 19;
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Select( 30, 7 );
        studio.Ribbon.SelectedIndex = 5;
        Execute( studio, "collapse-ribbon" );
        var restored = RestoreInSecondWindow( studio, "workspace.bookproof" );
        Assert.True( restored.State is { Mode: WorkMode.Edit, Editor: EditorView.Code, Flow: DocumentFlow.Continuous, Scope: BookViewScope.CurrentHtml, DarkPaper: true } );
        Assert.True( restored is { State: { ActiveSide: BookSide.Revision, ActivePath: "book.xhtml", RibbonCollapsed: true }, Ribbon.SelectedIndex: 5 } );
        var opened = restored.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( opened is { FontSize: 19, SelectionStart: 30, SelectionLength: 7 } );
        Assert.True( ReferenceEquals( restored.State, restored.Session.Workspace ) && ReferenceEquals( restored.State, restored.Session.Project.Workspace ) && !restored.Session.Dirty );
        studio.CloseTestSession();
    }

    // Introduced by 346ebd8c "Implement MODE-10 versioned project workspace persistence": a reopened project
    // restores PDF focus and the physical page without an initial follow jump. Issue #503 (TD-56): the save and the
    // second-window restore call RestoreInSecondWindow, so renaming the temp folder member to TempDirectory leaves
    // no copied block.
    [ AvaloniaFact( DisplayName = "Project restores PDF focus and physical page without an initial follow jump" ) ]
    public void ProjectRestoresPdfFocus()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        studio.State.FollowPdf = false;
        Execute( studio, "pdf-next" );
        var savedPage = studio.Session.Project.PdfPage;
        studio.State.FollowPdf = true;
        studio.PdfPages.ActivatePdfSource();
        var restored = RestoreInSecondWindow( studio, "pdf-focus.bookproof" );
        Assert.True( restored.State is { ThreeWay: true, PdfFocused: true, FollowPdf: true } && restored.Session.Project.PdfPage == savedPage );
        Assert.True( restored.DocumentStatus.Text!.StartsWith( "PDF ·", StringComparison.Ordinal ) && restored.Commands[ "view-code" ].All( c => !c.IsVisible ) );
        Assert.True( restored.PdfPages.Scan.PageCount == studio.PdfPages.Scan.PageCount && !restored.Session.Dirty );
        studio.CloseTestSession();
    }

    // Introduced by 94f32fb3 "Implement UI-12 optional text-aligned ruler with project persistence": the optional
    // ruler is hidden by default, preserves drafts and returns with the saved project. Issue #503 (TD-56): the save
    // and the second-window restore call RestoreInSecondWindow, so renaming the temp folder member to TempDirectory
    // leaves no copied block.
    [ AvaloniaFact( DisplayName = "Optional ruler stays hidden by default, preserves drafts and returns with the saved project" ) ]
    public void OptionalRulerStaysHiddenByDefault()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Assert.True( !studio.State.ShowRuler && !studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any() );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var committed = studio.Session.Project.After!.GetDocumentSource( buffer.Path );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Ruler draft" ) );
        var pending = buffer.Draft;
        Execute( studio, "ruler" );
        studio.UpdateLayout();
        var ruler = studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Single();
        Assert.True( ruler.Bounds is { Width: > 100, Height: 20 } );
        var appearance = StudioAppearance.Current;
        StudioAppearance.Show( AppearancePreference.Light );
        Dispatcher.UIThread.RunJobs();
        var lightInk = ( ( ISolidColorBrush ) ruler.Ink! ).Color;
        StudioAppearance.Show( AppearancePreference.Dark );
        Dispatcher.UIThread.RunJobs();
        Assert.True( ( ( ISolidColorBrush ) ruler.Ink! ).Color != lightInk, "Ruler ink must keep responding to Avalonia theme resources." );
        StudioAppearance.Show( appearance );
        Assert.True( studio.State.ShowRuler && buffer.Modified && buffer.Draft == pending && studio.Session.Project.After.GetDocumentSource( buffer.Path ) == committed );
        SaveCapture( studio, "optional-ruler.png" );
        Execute( studio, "view-code" );
        Assert.True( studio.State.ShowRuler && !studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any() && CommandControlsDisabled( studio, "ruler" ) );
        Execute( studio, "view-split" );
        Assert.Single( studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>() );
        Pump( studio.Session.ApplyDraftsAsync() );
        var restored = RestoreInSecondWindow( studio, "ruler.bookproof" );
        Assert.True( restored.State.ShowRuler && restored.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Count() == 1 );
        Assert.DoesNotContain( "Document view ruler", restored.Session.Project.After!.GetDocumentSource( buffer.Path ), StringComparison.Ordinal );
        studio.CloseTestSession();
    }

    // Introduced by d8b080cc "Implement MODE-09 independent comparison content and document view scopes": the
    // comparison content scope is independent of the visible book scope and pending drafts and is saved. Issue #503
    // (TD-56): the save and the second-window restore call RestoreInSecondWindow, so renaming the temp folder
    // member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Comparison content scope is independent of visible book scope and pending drafts" ) ]
    public void ComparisonContentScopeIsIndependentOfVisibleBookScope()
    {
        var before = Task.Run( () => Book.LoadBytesAsync( "original.html", Encoding.UTF8.GetBytes( Source( "Alpha main.", "Old note." ) ) ) ).GetAwaiter().GetResult();
        var after = Sample( "revision.epub" );
        Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", Source( "Beta main.", "New note." ) ) );
        var studio = OpenBooks( before, after );
        Execute( studio, "view-code", "entire-epub" );
        var changes = Find<ListBox>( studio, "StudioChanges" );
        Assert.True( changes.Items.OfType<TextChange>().All( c => ( c.BeforeText + c.AfterText ).Contains( "main", StringComparison.OrdinalIgnoreCase ) || ( c.BeforeText + c.AfterText ).Contains( "Alpha" ) ) );
        var mainChanges = changes.Items.OfType<TextChange>().ToArray();
        Assert.True( mainChanges.Length > 0 );
        var buffer = RewriteDraft( studio, "book.xhtml", "Beta main.", "Pending main draft." );
        var draft = buffer.Draft;
        Execute( studio, "compare-notes" );
        Assert.True( studio.State is { Scope: BookViewScope.EntireEpub, Editor: EditorView.Code } && buffer.Modified && buffer.Draft == draft );
        var notes = changes.Items.OfType<TextChange>().ToArray();
        Assert.True( notes.Length > 0 && notes.All( c => !( c.BeforeText + c.AfterText ).Contains( "Alpha" ) ) );
        Assert.True( Find<MenuItem>( studio, "StudioComparisonOptions" ).Header!.ToString()!.Contains( "Notes" ) && Find<TextBlock>( studio, "StudioCorrectionCaption" ).Text!.Contains( "Footnotes" ) );
        Execute( studio, "compare-all" );
        Assert.True( changes.Items.OfType<TextChange>().Count() >= 2 && studio.State.Scope == BookViewScope.EntireEpub );
        Execute( studio, "current-html" );
        Assert.True( studio.Session.Project.Options.Scope == TextScope.All && studio.State.Scope == BookViewScope.EntireEpub && buffer.Draft == draft );
        Execute( studio, "compare-main" );
        Assert.True( changes.Items.OfType<TextChange>().Select( c => c.Fingerprint ).SequenceEqual( mainChanges.Select( c => c.Fingerprint ) ) );
        buffer.Discard();
        Execute( studio, "compare-notes" );
        var restored = RestoreInSecondWindow( studio, "comparison-scope.bookproof" );
        Assert.True( restored.Session.Project.Options.Scope == TextScope.Footnotes && restored.State.Scope == BookViewScope.EntireEpub );
        studio.CloseTestSession();
        restored.CloseTestSession();
        return;
        string Source( string main, string note ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Scope fixture</title></head><body><p>" + main + "<a id='r' role='doc-noteref' href='#n'>1</a></p><aside id='n' role='doc-footnote'><p>" + note + " <a role='doc-backlink' href='#r'>back</a></p></aside></body></html>";
    }

    [ AvaloniaFact( DisplayName = "Code status reports actual caret, source type, encoding and pending UTF8 export" ) ]
    public void CodeStatusReportsActualCaret()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var original = Task.Run( () => Book.LoadBytesAsync( "legacy.html", Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'/></head><body><p>Legacy source.</p></body></html>" ) ) ).GetAwaiter().GetResult();
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Execute( studio, "view-code" );
        Assert.True( studio.SourcePositionStatus.IsVisible && studio.SourcePositionStatus.Text!.Contains( "HTML · WINDOWS-1250" ) && studio.DocumentStatus.Text!.Contains( "Read-only" ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        Execute( studio, "view-code" );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.TextArea.Focus();
        source.CaretOffset = source.Text.IndexOf( "judgement", StringComparison.Ordinal ) + 4;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains( $"XHTML · UTF-8 · Source {source.TextArea.Caret.Line}:{source.TextArea.Caret.Column}", studio.SourcePositionStatus.Text, StringComparison.Ordinal );
        source.Text = source.Text.Replace( "OCR error", "Status draft" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.SourcePositionStatus.Text!.Contains( "UTF-8 on Apply" ) && studio.DocumentStatus.Text!.Contains( "Draft" ) );
        Execute( studio, "view-design" );
        Assert.False( studio.SourcePositionStatus.IsVisible );
    }
}
