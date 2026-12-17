using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform;
using AvaloniaEdit.Editing;
using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    /// <summary>Supplied icons that a feature reserves before it places them, by the feature that will; every icon is placed now.</summary>
    private static readonly ImmutableDictionary<string, string> ReservedIcons = ImmutableDictionary<string, string>.Empty;

    // Icon arguments of the control helpers, named icon fields and tuple elements, and glyphs placed directly. Issues
    // #647 and #646: the ribbon pages that modules contribute name their icons through the ribbon tools (Small, Large,
    // Icon), menus and toggles with catalog captions, and the dock actions name theirs as the third record value. #651
    // (1f621c62) moved the dock actions into Shell, so their captions come from any module catalog, not only UiText.
    [ GeneratedRegex( "\\b(?:Cmd|IconCommand|OutlineCommand|RibbonSmall|RibbonLarge|RibbonSplit)\\(\\s*\"[^\"]*\",\\s*[^\"()]*,\\s*\"(?<icon>[a-z-]+)\"|\\bRibbon(?:Icon)?Menu\\(\\s*UiText\\.\\w+,\\s*\"(?<icon>[a-z-]+)\"|\\bGlyph\\(\\s*\"(?<icon>[a-z-]+)\"|\\b\\w*Icon\\s*[:=]\\s*\"(?<icon>[a-z-]+)\"|\\btools\\.(?:Small|Large|Icon)\\(\\s*\"[^\"]*\",\\s*\"[^\"]*\",\\s*\"(?<icon>[a-z-]+)\"|\\b(?:Menu|Toggle)\\(\\s*(?:\"[^\"]*\",\\s*)?text\\(\\s*\"[^\"]*\"\\s*\\),\\s*\"(?<icon>[a-z-]+)\"|\\bnew\\(\\s*\"[^\"]*\",\\s*\\w*Text\\.\\w+,\\s*\"(?<icon>[a-z-]+)\"" ) ]
    private static partial Regex PlacedIconSource();

    private void Editing()
    {
        Test( "Document view dialog validates margins and resets its working copy",
            () =>
        {
            var paper = new DocumentPresentation
            {
                Width = 960,
                Left = 40,
                FitToPane = false
            };
            var dialog = new DialogViewWindow( new PresentationDialog( paper, 1.5 ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Find<NumericUpDown>( dialog, "PresentationLeft" ).Value = 500;
            var typography = Find<ComboBox>( dialog, "PresentationTypography" );
            typography.SelectedItem = typography.Items.OfType<ViewChoice<DocumentTypography>>().Single( item => item.Value == DocumentTypography.Proofing );
            var font = Find<ComboBox>( dialog, "PresentationFont" );
            font.SelectedItem = font.Items.OfType<ViewChoice<ReadingFont>>().Single( item => item.Value == ReadingFont.Monospace );
            Dispatcher.UIThread.RunJobs();
            Check( !Find<Button>( dialog, "PresentationApply" ).IsEnabled );
            Find<Button>( dialog, "PresentationReset" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( Find<NumericUpDown>( dialog, "PresentationWidth" ).Value == 740 && Find<NumericUpDown>( dialog, "PresentationZoom" ).Value == 100 && Find<CheckBox>( dialog, "PresentationFit" ).IsChecked == true );
            Check( typography.SelectedItem is ViewChoice<DocumentTypography> { Value: DocumentTypography.Book } );
            Check( font.SelectedItem is ViewChoice<ReadingFont> { Value: ReadingFont.Book } );
            Check( paper is { Width: 960, Left: 40, FitToPane: false } );
            SaveCapture( dialog, "document-view-preferences.png" );
            dialog.Close();
        } );
        // Issue #135 (FLOW-08): page size, margins, zoom and wrapping are view preferences of one source with a clear
        // reset, and changing them keeps drafts and the PDF as they were. Issue #501 (TD-54): the scripted answer
        // ignores the presentation and zoom the dialog opens with, so it comes from AnswerPresentation, shared with the
        // EPUB export test. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so renaming the
        // temp folder member to TempDirectory leaves no copied block.
        // #646 and #619. The owner window can stay open while the active document changes underneath the dialog.
        Test( "A delayed presentation choice cannot resize the next chapter",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-split" );
            var state = studio.State;
            var side = state.ActiveSide;
            var first = state.ViewFor( side, "book.xhtml" );
            var second = state.ViewFor( side, "second.xhtml" );
            var zoom = ( first.Zoom, second.Zoom );
            Check( state.ActivePath == "book.xhtml" );
            studio.DialogAnswers.Presentation = ( paper, _ ) =>
            {
                state.ActivePath = "second.xhtml";
                return Task.FromResult<PresentationChoice?>( new( paper, 1.75 ) );
            };
            Execute( studio, "document-view-preferences" );
            Check( state.ActivePath == "second.xhtml" && zoom == ( first.Zoom, second.Zoom ) );
            studio.CloseTestSession();
        } );

        Test( "Document view preferences reflow one source preserve drafts and reset independently of PDF",
            () =>
        {
            var ( studio, buffer, _ ) = StartupThreeWayRevision( "view-split" );
            var draft = ReplaceDemoError( studio, buffer, "Geometry draft" );
            var original = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var pdf = studio.Session.Project.PdfContent;
            var page = studio.Session.Project.PdfPage;
            AnswerPresentation( studio, new()
            {
                Width = 960,
                Height = 1200,
                Top = 40,
                Bottom = 50,
                Left = 60,
                Right = 70,
                FitToPane = false
            }, 1.4 );
            Execute( studio, "document-view-preferences" );
            studio.UpdateLayout();
            var flow = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single( f => f.Children.Any( c => c.Tag is DocumentLocation { Side: BookSide.Revision } ) );
            Check( flow.Presentation is { Width: 960, FitToPane: false } && Math.Abs( flow.FirstTextBounds.Width - 830 ) < 2 && flow.Bounds.Width >= 960 );
            Check( studio.State.PresentationFor( BookSide.Original ).Width == 740 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.4 && buffer.Modified && buffer.Draft == draft );
            Execute( studio, "continuous" );
            Check( studio.State.PresentationFor( BookSide.Revision ).Left == 60 );
            ReopenProject( studio, "document-geometry.bookproof" );
            Check( studio.State.PresentationFor( BookSide.Revision ) is { Width: 960, Bottom: 50, FitToPane: false } );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "reset-document-view" );
            Check( studio.State.PresentationFor( BookSide.Revision ) is { Width: 740, Left: 25, FitToPane: true } && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1 );
            Check( original.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && pdf.SequenceEqual( studio.Session.Project.PdfContent ) && studio.Session.Project.PdfPage == page );
            studio.ActivatePdfSource();
            Check( studio.SearchCommandsFor( "Document view preferences" ).Single().DisabledReason is not null );
            studio.CloseTestSession();
        } );

        // Issue #136 (CODE-16): Split can stack its panes vertically, and Code keeps its own persisted font size and
        // zoom without changing the shared draft. Issue #501 (TD-54): the scripted answers ignore the current Code
        // appearance, so it is a discard. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so
        // renaming the temp folder member to TempDirectory leaves no copied block.
        Test( "Stacked Split resizes vertically and persists Code appearance without changing the shared draft",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Text = code.Text.Replace( "OCR error", "Stacked draft" );
            code.Select( 12, 7 );
            code.CaretOffset = 19;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft;
            studio.DialogAnswers.SourceView = _ => Task.FromResult<SourceViewChoice?>( new( 19, 1.25, true ) );
            Execute( studio, "source-view-preferences" );
            studio.UpdateLayout();
            code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( Math.Abs( code.FontSize - 23.75 ) < .01 && code is { SelectionLength: 7, CaretOffset: 19 } && buffer.Draft == draft && buffer.Modified );
            var split = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) );
            var divider = split.Children.OfType<GridSplitter>().Single();
            Check( split.RowDefinitions.Count == 3 && divider.ResizeDirection == GridResizeDirection.Rows && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1 );
            var height = split.RowDefinitions[ 0 ].ActualHeight;
            divider.Focus();
            KeyStroke( studio, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null );
            studio.UpdateLayout();
            Check( split.RowDefinitions[ 0 ].ActualHeight > height + 8 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio > .5 );
            ReopenProject( studio, "stacked-code.bookproof" );
            Check( studio.State.StackedSplits[ BookSide.Revision ] && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ) is { SourceFontSize: 19, SourceZoom: 1.25 } && studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) ).RowDefinitions.Count == 3 );
            studio.DialogAnswers.SourceView = _ => Task.FromResult<SourceViewChoice?>( new( 13, 1, false ) );
            Execute( studio, "source-view-preferences" );
            Check( studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) ).ColumnDefinitions.Count == 3 );
        } );

        // Introduced by 89cbb73a "Implement REVIEW-02 file grouping and stable visible review selection": file grouping
        // and review filters keep a visible change selected, search full resource paths and persist. Issue #503
        // (TD-56): the project round trip calls the shared ReopenProject, so renaming the temp folder member to
        // TempDirectory leaves no copied block.
        Test( "File grouping and review filters retain a visible change and search full resource paths",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var bytes = Snapshot( original );
            var studio = OpenBooks( original, revision );
            Execute( studio, "sync-manual", "view-code" );
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 2 );
            list.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            var selected = ( TextChange ) list.SelectedItem!;
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Execute( studio, "group-changes-file" );
            studio.UpdateLayout();
            Check( ( ( TextChange ) list.SelectedItem! ).Fingerprint == selected.Fingerprint && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) );
            Check( studio.Commands[ "group-changes-file" ].OfType<MenuItem>().Single().IsChecked && studio.LeftHost.GetVisualDescendants().OfType<TextBlock>().Count( t => t.Classes.Contains( "studio-change-group" ) ) == 2 );
            var search = Find<TextBox>( studio, "StudioChangeSearch" );
            search.Text = "second.xhtml";
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 1 && ( ( TextChange ) list.SelectedItem! ).Fingerprint == selected.Fingerprint );
            search.Text = "";
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "reviewed" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 1 && ( ( TextChange ) list.SelectedItem! ).Fingerprint == selected.Fingerprint );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 1 && ( ( TextChange ) list.SelectedItem! ).Fingerprint != selected.Fingerprint );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 2 );
            ReopenProject( studio, "grouped-review.bookproof" );
            Check( studio.State.GroupChangesByFile && bytes.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && !studio.Session.HasDrafts );
        } );

        Test( "Comparison update retains the original change anchor marks pending drafts and clears resolved selection",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var bytes = Snapshot( original );
            var studio = OpenBooks( original, revision );
            Execute( studio, "sync-manual", "view-code" );
            var list = Find<ListBox>( studio, "StudioChanges" );
            list.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            var selected = ( TextChange ) list.SelectedItem!;
            Execute( studio, "reviewed" );
            RewriteDraft( studio, "second.xhtml", "Paragraph twenty:", "Paragraph thirty:" );
            Check( Find<TextBlock>( studio, "StudioChangeCount" ).Text!.Contains( "drafts pending" ) && ( ( TextChange ) list.SelectedItem! ).Fingerprint == selected.Fingerprint );
            Execute( studio, "apply-drafts" );
            var retained = ( TextChange ) list.SelectedItem!;
            Check( retained.BeforeStart == selected.BeforeStart && retained.BeforeText == selected.BeforeText && retained.Fingerprint != selected.Fingerprint && !studio.Session.Project.Reviewed.Contains( retained.Fingerprint ) );
            Check( !Find<TextBlock>( studio, "StudioChangeCount" ).Text!.Contains( "drafts pending" ) );
            RewriteDraft( studio, "second.xhtml", "Paragraph thirty:", "Paragraph 20:" );
            Execute( studio, "apply-drafts" );
            Check( list is { ItemCount: 1, SelectedItem: null } && Find<TextBlock>( studio, "StudioCorrectionCaption" ).Text == "No selected change", studio.GlobalStatus.Text! );
            Check( bytes.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
        } );

        Test( "PDF reference rectangles require explicit coordinates follow zoom and never imply verification",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.UpdateLayout();
            var bytes = studio.Session.Project.PdfContent;
            var reviewed = studio.Session.Project.Reviewed.ToArray();
            var image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( image.Region is null && studio.Session.Project.PdfRegions.Count == 0 );
            studio.DialogAnswers.PdfRegion = current => Task.FromResult<PdfReferenceRegion?>( current with
            {
                X = .2,
                Y = .3,
                Width = .25,
                Height = .2
            } );
            Execute( studio, "pdf-reference-region" );
            studio.UpdateLayout();
            var region = image.Region!;
            Check( region is { X: .2, Y: .3, Width: .25, Height: .2 } && Math.Abs( image.RegionBounds.Width - image.Bounds.Width * .25 ) < .01 && reviewed.SequenceEqual( studio.Session.Project.Reviewed ) );
            studio.ZoomSlider.Value = 200;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( image.Region == region && Math.Abs( image.RegionBounds.Y - image.Bounds.Height * .3 ) < .01 );
            Execute( studio, "pdf-fit" );
            studio.UpdateLayout();
            SaveCapture( studio, "pdf-reference-rectangle.png" );
            Execute( studio, "pdf-next" );
            Check( image.Region is null );
            Execute( studio, "pdf-previous" );
            Check( image.Region == region );
            var path = Path.Combine( TempDirectory, "pdf-regions.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( image.Region == region && studio.Session.Project.Reviewed.SequenceEqual( reviewed ) );
            Execute( studio, "pdf-clear-region" );
            Check( image.Region is null );
            var foreignHash = ( region.SourceHash[ 0 ] == 'A' ? "B" : "A" ) + region.SourceHash[ 1 .. ];
            var version = studio.Session.ChangeVersion;
            studio.Session.SetPdfRegion( region with
            {
                SourceHash = foreignHash
            } );
            Check( studio.Session.ChangeVersion == version + 1 && studio.Session.Dirty );
            Pump( studio.RefreshLiveAsync() );
            image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( image.Region is null );
            Check( studio.Session.ClearPdfRegion( foreignHash, region.Page ) && !studio.Session.ClearPdfRegion( foreignHash, region.Page ) && studio.Session.Project.PdfRegions.Count == 0 );
            studio.DialogAnswers.PdfRegion = current => Task.FromResult<PdfReferenceRegion?>( current with
            {
                X = .9,
                Width = .5
            } );
            Execute( studio, "pdf-reference-region" );
            Check( image.Region is null && studio.Session.Project.PdfRegions.Count == 0 );
            studio.DialogAnswers.PdfRegion = ScriptedDialogs.Unchanged;
            Execute( studio, "pdf-reference-region" );
            Check( image.Region is not null );
            Pump( studio.LoadLivePdfAsync( [ .. bytes ], "replacement.pdf" ) );
            Check( studio.Session.Project.PdfRegions.Count == 0 && bytes.SequenceEqual( studio.Session.Project.PdfContent ) );
        } );

        Test( "PDF region dialog rejects empty and out-of-page coordinates",
            () =>
        {
            var dialog = new DialogViewWindow( new PdfRegionDialog( new( new string( 'A', 64 ), 1, .1, .1, .2, .2 ), 3 ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Check( Find<Button>( dialog, "RegionApply" ).IsEnabled );
            Find<NumericUpDown>( dialog, "RegionX" ).Value = 95;
            Dispatcher.UIThread.RunJobs();
            Check( !Find<Button>( dialog, "RegionApply" ).IsEnabled );
            Find<NumericUpDown>( dialog, "RegionX" ).Value = 10;
            Find<NumericUpDown>( dialog, "RegionWidth" ).Value = 0;
            Dispatcher.UIThread.RunJobs();
            Check( !Find<Button>( dialog, "RegionApply" ).IsEnabled );
            dialog.Close();
        } );

        Test( "PDF verification is an explicit page-bound user action independent of Reviewed and survives project reopen",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            var pdf = studio.Session.Project.PdfContent;
            var reviewed = studio.Session.Project.Reviewed.ToArray();
            Check( studio.CurrentPdfVerification() is null && studio.Session.Project.PdfVerifications.Count == 0 );
            Execute( studio, "verify-pdf" );
            var proof = studio.CurrentPdfVerification();
            Check( proof is not null && proof.Page == studio.Session.Project.PdfPage && reviewed.SequenceEqual( studio.Session.Project.Reviewed ) );
            Check( Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "Manually verified against PDF page" ) );
            Execute( studio, "pdf-next" );
            Check( studio.CurrentPdfVerification() == proof );
            Execute( studio, "verify-pdf" );
            Check( studio.CurrentPdfVerification() is null && studio.Session.Project.PdfVerifications.Count == 0 );
            Execute( studio, "verify-pdf" );
            Check( studio.CurrentPdfVerification() is null && studio.GlobalStatus.Text!.Contains( "resolved physical PDF page" ) );
            Execute( studio, "pdf-previous", "verify-pdf" );
            proof = studio.CurrentPdfVerification();
            Check( proof is not null );
            var path = Path.Combine( TempDirectory, "pdf-verification.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            Check( studio.CurrentPdfVerification() == proof && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "Manually verified" ) );
            Pump( studio.LoadLivePdfAsync( [ .. pdf ], "replacement.pdf" ) );
            Check( studio.Session.Project.PdfVerifications.Count == 0 && studio.CurrentPdfVerification() is null && pdf.SequenceEqual( studio.Session.Project.PdfContent ) && reviewed.SequenceEqual( studio.Session.Project.Reviewed ) );
        } );

        Test( "PDF verification becomes stale after moved edited recalibrated or reselected-region change context",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual", "view-code", "verify-pdf" );
            var proof = studio.CurrentPdfVerification()!;
            var original = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "The judgement", "Additional opening words. The judgement" ) );
            Execute( studio, "apply-drafts" );
            Check( studio.CurrentPdfVerification() is null && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "verification is stale" ) );
            Check( ( ( TextChange ) Find<ListBox>( studio, "StudioChanges" ).SelectedItem! ).Fingerprint == proof.Fingerprint, "An unrelated prefix changed the stable original hunk identity." );
            Execute( studio, "verify-pdf" );
            Check( studio.CurrentPdfVerification() is not null && studio.Session.Project.PdfVerifications.Count == 1 );
            Find<NumericUpDown>( studio, "StudioPdfOffset" ).Value = 1;
            Dispatcher.UIThread.RunJobs();
            Check( studio.CurrentPdfVerification() is null );
            Find<NumericUpDown>( studio, "StudioPdfOffset" ).Value = 0;
            Dispatcher.UIThread.RunJobs();
            studio.DialogAnswers.PdfRegion = current => Task.FromResult<PdfReferenceRegion?>( current with
            {
                X = .2,
                Y = .2,
                Width = .3,
                Height = .3
            } );
            Execute( studio, "pdf-reference-region" );
            Check( studio.CurrentPdfVerification() is null );
            Execute( studio, "verify-pdf" );
            Check( studio.CurrentPdfVerification()?.Region is not null );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "OCR mistake" ) );
            Execute( studio, "apply-drafts" );
            Check( studio.CurrentPdfVerification() is null && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "verification is stale" ) );
            var selected = ( ( TextChange ) Find<ListBox>( studio, "StudioChanges" ).SelectedItem! ).Fingerprint;
            var path = Path.Combine( TempDirectory, "stale-pdf-verification.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            var list = Find<ListBox>( studio, "StudioChanges" );
            list.SelectedItem = list.Items.OfType<TextChange>().Single( c => c.Fingerprint == selected );
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            Check( studio.CurrentPdfVerification() is null && original.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && studio.Session.Project.Reviewed.Count == 0 );
        } );

        Test( "Format source is one native undoable draft edit and never applies other resources",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var source = editor.Text;
            var caret = source.IndexOf( "judgement", StringComparison.Ordinal );
            editor.Select( caret, 9 );
            editor.CaretOffset = caret + 9;
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, other.Draft + "<!-- unrelated draft -->" );
            var preserved = other.Draft;
            Execute( studio, "format-source" );
            Check( editor.Text != source && editor.SelectedText == "judgement" && studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified && book.GetDocumentSource( "book.xhtml" ) == source && other.Draft == preserved );
            editor.TextArea.Focus();
            KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
            Check( editor.Text == source && !studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified && other.Draft == preserved );
            editor.Text = "<html";
            Execute( studio, "format-source" );
            Check( editor.Text == "<html" && studio.GlobalStatus.Text!.Contains( "invalid" ) );
        } );

        Test( "Clean HTML requires an exact preview and preserves cancellation concurrent drafts and native Undo",
            () =>
        {
            var ( studio, book, editor ) = OpenNavigationCode();
            editor.Text = editor.Text.Replace( "judgement", "<b class='x x'>judgement</b>" );
            var source = editor.Text;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            editor.Select( source.IndexOf( "judgement", StringComparison.Ordinal ), 9 );
            editor.CaretOffset = editor.SelectionStart + 9;
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, other.Draft + "<!-- unrelated -->" );
            var preserved = other.Draft;
            var dialog = new DialogViewWindow( new SourceCleanupDialog( source ) )
            {
                Width = 680
            };
            dialog.Show( studio );
            dialog.UpdateLayout();
            var boxes = dialog.GetVisualDescendants().OfType<TextBox>().Where( b => b.IsReadOnly ).ToArray();
            Check( boxes.Length == 2 && boxes.All( b => b.Text == source ) );
            dialog.GetVisualDescendants().OfType<CheckBox>().Single( b => b.Content?.ToString()!.StartsWith( "Convert b/i", StringComparison.Ordinal ) == true ).IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Check( boxes.Any( b => b.Text!.Contains( "<strong" ) ) && buffer.Draft == source );
            dialog.Close();
            studio.DialogAnswers.Cleanup = _ => Task.FromResult<SourceCleanupPreview?>( null );
            Execute( studio, "clean-html" );
            Check( editor.Text == source );
            studio.DialogAnswers.Cleanup = value => Task.FromResult<SourceCleanupPreview?>( SourceCleanup.Preview( value, new( true, true, true ) ) );
            Execute( studio, "clean-html" );
            Check( editor.Text.Contains( "<strong class='x'>judgement</strong>" ) && editor.SelectedText == "judgement" && other.Draft == preserved && !book.GetDocumentSource( "book.xhtml" ).Contains( "<strong" ) );
            editor.TextArea.Focus();
            KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
            Check( editor.Text == source );
            studio.DialogAnswers.Cleanup = value =>
                    {
                        studio.Session.UpdateDraft( buffer, value + "<!-- newer -->" );
                        return Task.FromResult<SourceCleanupPreview?>( SourceCleanup.Preview( value, new( true, true, true ) ) );
                    };
            Execute( studio, "clean-html" );
            Check( buffer.Draft.EndsWith( "<!-- newer -->", StringComparison.Ordinal ) && studio.GlobalStatus.Text!.Contains( "changed while" ) );
            editor.Text = "<html";
            Execute( studio, "clean-html" );
            Check( buffer.Draft == "<html" && studio.GlobalStatus.Text!.Contains( "invalid" ) );
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Check( studio.SearchCommandsFor( "Clean HTML" ).Single().DisabledReason is not null );
            studio.CloseTestSession();
        } );

        Test( "Source structural commands retain reverse selections native Undo and unrelated drafts",
            () =>
        {
            var ( studio, book, editor ) = OpenNavigationCode();
            var source = editor.Text;
            var start = source.IndexOf( "judgement", StringComparison.Ordinal );
            editor.TextArea.Selection = Selection.Create( editor.TextArea, start + 9, start );
            editor.CaretOffset = start;
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, other.Draft + "<!-- unrelated -->" );
            var preserved = other.Draft;
            studio.DialogAnswers.SourceTag = _ => Task.FromResult<string?>( "em" );
            Execute( studio, "source-wrap" );
            Check( editor.SelectedText == "judgement" && editor.CaretOffset == editor.SelectionStart && editor.Text.Contains( "<em>judgement</em>" ) );
            studio.DialogAnswers.SourceTag = _ => Task.FromResult<string?>( "strong" );
            Execute( studio, "source-rename" );
            Check( editor.Text.Contains( "<strong>judgement</strong>" ) && editor.SelectedText == "judgement" );
            Execute( studio, "source-unwrap" );
            Check( editor.Text == source && editor.SelectedText == "judgement" && editor.CaretOffset == start );
            editor.TextArea.Focus();
            KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
            Check( editor.Text.Contains( "<strong>judgement</strong>" ) && other.Draft == preserved && book.GetDocumentSource( "book.xhtml" ) == source );
            studio.DialogAnswers.SourceTag = _ =>
                    {
                        editor.CaretOffset = 0;
                        return Task.FromResult<string?>( "em" );
                    };
            var stable = editor.Text;
            Execute( studio, "source-rename" );
            Check( editor.Text == stable && studio.GlobalStatus.Text!.Contains( "selection changed" ) );
            editor.Text = "<html";
            Execute( studio, "source-unwrap" );
            Check( editor.Text == "<html" && studio.GlobalStatus.Text!.Contains( "invalid" ) );
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Execute( studio, "view-code" );
            Check( studio.SearchCommandsFor( "Unwrap containing" ).Single().DisabledReason is not null );
            studio.CloseTestSession();
        } );

        Test( "Global status retains validation local processing position and zoom independently of messages",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var label = Find<TextBlock>( studio, "StudioValidationStatusText" );
            Check( label.Text == "Validation: no revision" );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Execute( studio, "view-code" );
            PumpPosition( studio );
            Check( label.Text!.Contains( "errors" ) && label.Text.Contains( "warnings" ) );
            var result = label.Text;
            studio.GlobalStatus.Text = "A transient editing message";
            Check( label.Text == result && Find<TextBlock>( studio, "StudioLocalProcessing" ).Text == "Local processing" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            studio.Session.UpdateDraft( buffer, "<html" );
            Check( label.Text == "Drafts unvalidated" && AutomationProperties.GetHelpText( studio.ValidationStatus )!.Contains( "1 invalid" ) );
            studio.ValidationStatus.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 1 && buffer.Draft == "<html" && label.Text == "Drafts unvalidated" );
            studio.Session.UpdateDraft( buffer, source );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = Without( profile.AllowedElements, "p" )
            } );
            Check( label.Text == "Validation stale" );
            Execute( studio, "validation" );
            Check( label.Text!.Contains( "errors" ) && label.Text.Contains( "warnings" ) );
            studio.Width = 980;
            studio.Height = 680;
            PumpPosition( studio );
            studio.UpdateLayout();
            var controls = new Control[]
            {
                studio.ValidationStatus,
                studio.GlobalStatus,
                Find<TextBlock>( studio, "StudioLocalProcessing" ),
                studio.PositionStatus,
                studio.ZoomLabel,
                studio.ZoomSlider
            };
            foreach ( var control in controls )
            {
                var point = control.TranslatePoint( default, studio )!.Value;
                Check( control.Bounds.Width > 15 && point.X >= 0 && point.X + control.Bounds.Width <= studio.Bounds.Width && point.Y + control.Bounds.Height <= studio.Bounds.Height,
                    "Status cell clipped: " + control.Name );
            }
            Check( studio.GlobalStatus.Bounds.Width > 40 && studio.PositionStatus.Text!.Length > 0 && studio.ZoomSlider.IsEnabled );
            Execute( studio, "theme-dark" );
            Check( label.Text!.Contains( "warnings" ) && studio.ValidationStatus.IsVisible );
            Execute( studio, "theme-light" );
        } );

        // Issue #53 (THEME-06): every supplied icon geometry is used by a command or a placed control, or reserved by
        // name for the design issue that will place it, so an unused or unknown icon fails. Issue #501 (TD-54): every
        // icon is placed now, so the reservation table is an empty read-only map. Issue #503 (TD-56): the manifest ids
        // come from ManifestIconIds, so renaming the repository root member to _repositoryRoot leaves no copied block.
        Test( "Every supplied icon geometry represents a command or a placed control unless a planned command reserves it",
            () =>
        {
            var manifestIds = ManifestIconIds();
            var ids = manifestIds.ToHashSet( StringComparer.Ordinal );
            // The print ribbons place their commands from their own catalogue.
            var commandIcons = StudioCommandCatalog.Definitions.Select( definition => definition.Icon )
                .OfType<string>()
                .Concat( PrintRibbonCommands.Create().Select( command => command.Icon ) )
                .ToHashSet( StringComparer.Ordinal );
            Check( ids.Count == manifestIds.Length && commandIcons.IsSubsetOf( ids ), "A command names an icon outside the supplied geometry" );
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            studio.UpdateLayout();
            var placed = studio.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Select( path => path.Data ).ToHashSet();

            // Other ribbon tabs, dock menus and validation rows exist only while shown, so their sources name the placement.
            // Issues #646 and #677: ribbons and dialogs that place icons live in module packages, so every source
            // project is read, not only the application's.
            var sourcePlaced = Directory.EnumerateFiles( Path.Combine( _repositoryRoot, "src" ), "*.cs", SearchOption.AllDirectories )
                .Where( path => !path.Split( Path.DirectorySeparatorChar ).Intersect( [ "bin", "obj" ] ).Any() )
                .SelectMany( path => PlacedIconSource().Matches( File.ReadAllText( path ) ) )
                .Select( match => match.Groups[ "icon" ].Value )
                .ToHashSet( StringComparer.Ordinal );
            var unconnected = ids
                .Where( id => !commandIcons.Contains( id ) && !sourcePlaced.Contains( id ) && !placed.Contains( StudioControls.IconGeometry( id ) ) )
                .Order( StringComparer.Ordinal )
                .ToArray();
            Check( unconnected.SequenceEqual( ReservedIcons.Keys.Order( StringComparer.Ordinal ) ),
                "Icons without a command or control: " + string.Join( ", ", unconnected.Except( ReservedIcons.Keys ) ) + "; reserved icons now in use: " + string.Join( ", ", ReservedIcons.Keys.Except( unconnected ) ) );
            Check( studio.SearchCommandsFor( "theme" ).Any( match => match.Icon == "dark" ), "Command search lost the command icons" );
        } );

        // Introduced by cebdef47 "Reuse native icon geometry across light and dark themes" (no issue cited): every
        // action icon shares cached native geometry and recolors live without dark artwork. Issue #503 (TD-56): the
        // manifest ids come from ManifestIconIds, so renaming the repository root member to _repositoryRoot leaves no
        // copied block.
        Test( "All action icons share cached native geometry and recolor live without dark artwork",
            () =>
        {
            var ids = ManifestIconIds();
            Check( ids.Length > 0 );
            var studio = Track( new StudioWindow( ScriptedRuntime(), "edit", mockup: true ) );
            var panel = new WrapPanel();
            var paths = new List<Avalonia.Controls.Shapes.Path>();
            foreach ( var id in ids )
            {
                foreach ( var size in new[] { 16d, 20d, 24d } )
                {
                    var icon = StudioControls.Glyph( id );
                    icon.Width = icon.Height = size;
                    var path = ( Avalonia.Controls.Shapes.Path ) icon.Child!;
                    var second = ( Avalonia.Controls.Shapes.Path ) StudioControls.Glyph( id ).Child!;
                    Check( path.Data is StreamGeometry && ReferenceEquals( path.Data, second.Data ) && path.Fill is null && path.StrokeThickness == 1.75 );
                    paths.Add( path );
                    panel.Children.Add( icon );
                }
            }

            var gallery = Track( new Window
            {
                Width = 640,
                Height = 480,
                Content = panel,
                Classes = { "studio" }
            } );
            StudioAppearance.Show( AppearancePreference.Light );
            gallery.Show();
            gallery.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var data = paths.Select( p => p.Data ).ToArray();
            var light = paths.Select( p => ( ( ISolidColorBrush ) p.Stroke! ).Color ).ToArray();
            Check( light.All( c => c == Color.Parse( "#263244" ) ) );
            StudioAppearance.Show( AppearancePreference.Dark );
            Dispatcher.UIThread.RunJobs();
            gallery.UpdateLayout();
            Check( paths.Select( ( p, i ) => ReferenceEquals( p.Data, data[ i ] ) && ( ( ISolidColorBrush ) p.Stroke! ).Color == Color.Parse( "#E4E8EF" ) ).All( v => v ) );
            Check( ReferenceEquals( ( ( Avalonia.Controls.Shapes.Path ) StudioControls.Glyph( "unknown-icon" ).Child! ).Data,
                ( ( Avalonia.Controls.Shapes.Path ) StudioControls.Glyph( "document" ).Child! ).Data ) );
            gallery.Close();
            StudioAppearance.Show( AppearancePreference.Light );
            studio.CloseTestSession();
        } );

        Test( "Semantic icon brushes match the shared light dark tokens and disabled command state",
            () =>
        {
            using var tokens = JsonDocument.Parse( File.ReadAllText( Path.Combine( _repositoryRoot, "src/BookProof.UI/Assets/Icons/themes.json" ) ) );
            var studio = Track( new StudioWindow( ScriptedRuntime(), "edit", mockup: true ) );
            var panel = new StackPanel();
            var paths = new Dictionary<string, Avalonia.Controls.Shapes.Path>();
            foreach ( var role in new[]
            {
                "normal",
                "muted",
                "selected",
                "success",
                "danger",
                "warning",
                "disabled"
            } )
            {
                var icon = StudioControls.Glyph( "document", role == "normal" ? null : role );
                paths[ role ] = ( Avalonia.Controls.Shapes.Path ) icon.Child!;
                panel.Children.Add( icon );
            }
            var button = studio.Cmd( "accept", "Accept", "accept" );
            button.IsEnabled = false;
            panel.Children.Add( button );
            var gallery = Track( new Window
            {
                Width = 300,
                Height = 360,
                Content = panel,
                Classes = { "studio" }
            } );
            gallery.Show();
            ( AppearancePreference Preference, PlatformColorValues? Platform, string Key )[] themes =
            [
                ( AppearancePreference.Light, null, "light" ),
                ( AppearancePreference.Dark, null, "dark" ),
                ( AppearancePreference.Light, HighContrastPlatform( PlatformThemeVariant.Light ), "high-contrast-light" ),
                ( AppearancePreference.Dark, HighContrastPlatform( PlatformThemeVariant.Dark ), "high-contrast-dark" )
            ];
            foreach ( var ( preference, platform, key ) in themes )
            {
                StudioAppearance.Show( preference, platform );
                Dispatcher.UIThread.RunJobs();
                gallery.UpdateLayout();
                var theme = tokens.RootElement.GetProperty( key );
                foreach ( var ( role, path ) in paths )
                {
                    var token = role switch
                    {
                        "normal" => "foreground",
                        "selected" => "accent",
                        _ => role
                    };
                    Check( ( ( ISolidColorBrush ) path.Stroke! ).Color == Color.Parse( theme.GetProperty( token ).GetString()! ),
                        key + " " + role );
                }
                var disabled = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
                Check( ( ( ISolidColorBrush ) disabled.Stroke! ).Color == Color.Parse( theme.GetProperty( "disabled" ).GetString()! ) );
                button.IsEnabled = true;
                Dispatcher.UIThread.RunJobs();
                Check( ( ( ISolidColorBrush ) disabled.Stroke! ).Color == Color.Parse( theme.GetProperty( "success" ).GetString()! ) );
                button.IsEnabled = false;
            }
            gallery.Close();
            StudioAppearance.Show( AppearancePreference.Light );
            studio.CloseTestSession();
        } );

        Test( "Original reading copies real selections in every view and blocks keyboard and source write paths",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            var revision = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( revision, revision.Draft + "<!-- pending revision -->" );
            var pending = revision.Draft;
            foreach ( var scope in new[] { BookViewScope.CurrentHtml, BookViewScope.EntireEpub } )
            {
                foreach ( var flow in new[] { DocumentFlow.Pages, DocumentFlow.Continuous } )
                {
                    foreach ( var view in new[] { "view-code", "view-split", "view-design" } )
                    {
                        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
                        studio.State.Scope = scope;
                        studio.State.Flow = flow;
                        Pump( studio.ExecuteAsync( view ) );
                        studio.UpdateLayout();
                        if ( view != "view-design" )
                        {
                            var code = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
                            var source = code.Text;
                            var offset = source.IndexOf( "judgement", StringComparison.Ordinal );
                            code.Select( offset, 9 );
                            code.CaretOffset = offset + 9;
                            code.TextArea.Focus();
                            code.ContextMenu!.Items.OfType<MenuItem>().Single( m => m.Header?.ToString() == "Copy selected source" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
                            Dispatcher.UIThread.RunJobs();
                            Check( ClipboardText() == "judgement" );
                            studio.KeyTextInput( "BROKEN" );
                            studio.KeyPress( Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null );
                            studio.KeyRelease( Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null );
                            KeyStroke( studio, Key.V, CommandKey, PhysicalKey.V, "v" );
                            Check( code.IsReadOnly && code.Text == source );
                        }
                        if ( view != "view-code" )
                        {
                            var display = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First( t => t.Tag is DocumentLocation { Side: BookSide.Original, Path: "book.xhtml" } && t.Inlines!.OfType<Run>().Sum( r => r.Text?.Length ?? 0 ) > 20 );
                            display.Focus();
                            display.SelectAll();
                            var selected = display.SelectedText;
                            Check( !string.IsNullOrWhiteSpace( selected ) );
                            display.ContextMenu!.Items.OfType<MenuItem>().Single( m => m.Header?.ToString() == "Copy selected text" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
                            Dispatcher.UIThread.RunJobs();
                            Check( ClipboardText() == selected );
                            studio.KeyTextInput( "BROKEN" );
                            Dispatcher.UIThread.RunJobs();
                            Check( display.SelectedText == selected && AutomationProperties.GetHelpText( display )!.Contains( "Read-only original" ) );
                        }
                        Check( studio.Session.Buffers.Where( b => b.Side == BookSide.Original ).All( b => b is { ReadOnly: true, Modified: false } ) && revision.Draft == pending && Preserved( original, bytes ) );
                    }
                }
            }

            var buffer = studio.Session.Open( BookSide.Original, "book.xhtml" );
            var refused = false;
            try
            {
                studio.Session.UpdateDraft( buffer, "<html/>" );
            }
            catch ( InvalidOperationException )
            {
                refused = true;
            }
            Check( refused && Preserved( original, bytes ) );
            studio.CloseTestSession();
            return;

            string? ClipboardText()
            {
                var task = studio.Clipboard!.TryGetTextAsync();
                Pump( task );
                return task.GetAwaiter().GetResult();
            }
        } );

        // Introduced by 83ccd10e "Verify presentation preferences never enter EPUB exports" (no issue cited): the
        // theme, paper, ruler, source fonts and document presentation preferences never reach an exported EPUB. Issue
        // #501 (TD-54): the scripted answer ignores the presentation and zoom the dialog opens with, so it comes from
        // AnswerPresentation. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so renaming
        // the temp folder member to TempDirectory leaves no copied block.
        Test( "EPUB export excludes theme paper ruler source fonts and all document presentation preferences",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var baseline = Snapshot( book );
            var before = Path.Combine( TempDirectory, "before-presentation.epub" );
            Pump( studio.ExportRevisionToAsync( before ) );
            Execute( studio, "view-split" );
            studio.DialogAnswers.SourceView = _ => Task.FromResult<SourceViewChoice?>( new( 23, 1.7, true ) );
            Execute( studio, "source-view-preferences" );
            AnswerPresentation( studio,
                new()
                {
                    Width = 920,
                    Height = 1150,
                    Top = 50,
                    Bottom = 60,
                    Left = 70,
                    Right = 80,
                    FitToPane = false,
                    Typography = DocumentTypography.Proofing,
                    Font = ReadingFont.Monospace
                },
                1.4 );
            Execute( studio, "document-view-preferences", "ruler", "paper-theme", "theme-dark", "entire-epub", "continuous" );
            var after = Path.Combine( TempDirectory, "after-presentation.epub" );
            Pump( studio.ExportRevisionToAsync( after ) );
            var first = Task.Run( () => Book.LoadAsync( before ) ).GetAwaiter().GetResult();
            var second = Task.Run( () => Book.LoadAsync( after ) ).GetAwaiter().GetResult();
            Check( baseline.Count == first.Resources.Count && first.Resources.Count == second.Resources.Count && baseline.All( r => first.Resources[ r.Key ].SequenceEqual( r.Value ) && second.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            Check( !studio.Session.HasDrafts && studio.State is { DarkPaper: true, ShowRuler: true } && studio.State.PresentationFor( BookSide.Revision ).Width == 920 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SourceFontSize == 23 );
            ReopenProject( studio, "presentation-only.bookproof" );
            Check( studio.State is { DarkPaper: true, ShowRuler: true } && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SourceFontSize == 23 );
            Check( studio.State.PresentationFor( BookSide.Revision ) is { Typography: DocumentTypography.Proofing, Font: ReadingFont.Monospace } );
            Check( baseline.All( r => studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            Execute( studio, "theme-system", "theme-light" );
        } );
    }

    /// <summary>Answers the document view dialog with this presentation and zoom, whatever it opens with.</summary>
    private static void AnswerPresentation( StudioWindow studio, DocumentPresentation presentation, double zoom ) =>
        studio.DialogAnswers.Presentation = ( _, _ ) => Task.FromResult<PresentationChoice?>( new( presentation, zoom ) );
}
