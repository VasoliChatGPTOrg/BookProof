using Avalonia.Automation;
using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string StylesPanelChapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>.prose { font-style: italic; }</style></head><body>"
        + "<p class='prose'>Alpha paragraph.</p><p class='prose'>Beta paragraph.</p><p>Plain paragraph.</p></body></html>";

    /// <summary>The paragraph count the Styles panel shows beside the style with <paramref name="styleId"/>.</summary>
    private static string? StylesPanelCount( StudioWindow studio, string styleId ) => studio.StylesPanelList.Children
        .OfType<StackPanel>()
        .Where( row => row.Children.OfType<Button>().Any( button => button.Tag as string == "select-style:" + styleId ) )
        .Select( row => row.Children.OfType<TextBlock>().Single().Text )
        .SingleOrDefault();

    /// <summary>Runs the panel's own ribbon command and checks that it shows and selects the panel with <paramref name="content"/>.</summary>
    private static void ShowPanelByCommand( StudioWindow studio, string pane, Control content )
    {
        Execute( studio, "panel-" + pane );
        studio.UpdateLayout();
        var dock = studio.ToolDock!;
        Check( !dock.IsHidden( pane ) && dock.IsSelected( pane ) && dock.ContentFor( pane ).GetLogicalDescendants().Contains( content ),
            $"The {pane} panel command did not show the panel with its content" );
    }

    /// <summary>Opens the Revision's book.xhtml and replaces <paramref name="find"/> in its draft, leaving the draft pending.</summary>
    private static SourceBuffer ReviseDraft( StudioWindow studio, string find, string replacement )
    {
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( find, replacement ) );
        return buffer;
    }

    /// <summary>The Styles chapter open in the Revision with one saved user style named <paramref name="name"/>.</summary>
    private ( StudioWindow Studio, NamedStyle Style ) OpenWithUserStyle( string name )
    {
        var studio = OpenRevisionSource( StylesPanelChapter );
        var style = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], name );
        Pump( studio.Session.ModifyStyleAsync( style ) );
        return ( studio, style );
    }

    private void StylesPanelChecks()
    {
        Test( "The Styles panel lists the book's styles with their use, applies them through the gallery commands and docks apart from the Inspector",
            () =>
        {
            var studio = OpenRevisionSource( StylesPanelChapter );
            var dock = studio.ToolDock!;
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            var inspectorShown = studio.InspectorHost.IsVisible;
            Check( dock.IsHidden( "styles" ) && !studio.SearchCommandsFor( "panel-styles" ).Any( match => match.Id == "panel-styles" && match.DisabledReason is not null ),
                "The Styles panel was not a hidden, available panel at start" );

            ShowPanelByCommand( studio, "styles", studio.StylesPanelList );
            var bodyUses = StyleUsage.Counts( book, BookStyles.Catalog( book ) )[ BookStyles.BodyId ];
            Check( StylesPanelCount( studio, "class:prose" ) == UiText.Format( UiText.StyleParagraphCount, 2 ) && bodyUses >= 1 && StylesPanelCount( studio, BookStyles.BodyId ) == UiText.Format( UiText.StyleParagraphCount, bodyUses ),
                $"The Styles panel did not count the paragraphs of each style: prose {StylesPanelCount( studio, "class:prose" )}, body {StylesPanelCount( studio, BookStyles.BodyId )}" );
            var count = studio.StylesPanelList.Children.OfType<StackPanel>().SelectMany( row => row.Children.OfType<TextBlock>() ).First();
            Check( AutomationProperties.GetName( count )?.Length > 0, "The style usage was not named for assistive technology" );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts, "Showing the Styles panel changed the book" );

            Execute( studio, "toggle-panel:styles" );
            Check( dock.IsHidden( "styles" ) && studio.State.Docking?.Panes[ "styles" ].Hidden == true && studio.InspectorHost.IsVisible == inspectorShown,
                "The View toggle did not hide the Styles panel on its own or persist it" );
            Execute( studio, "panel-styles" );
            Check( !dock.IsHidden( "styles" ) && studio.State.Docking?.Panes[ "styles" ].Hidden == false && !dock.IsHidden( "inspector" ),
                "The Styles panel did not reopen apart from the Inspector" );

            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 2 );
            var apply = studio.StylesPanelList.Children.OfType<StackPanel>().SelectMany( row => row.Children.OfType<Button>() ).Single( button => button.Tag as string == "select-style:class:prose" );
            Check( apply.IsEnabled && apply.ContextMenu is not null, "The panel's style row was not an enabled gallery command with style actions" );
            Execute( studio, "select-style:class:prose" );
            studio.UpdateLayout();
            var applied = studio.Session.Project.After!;
            Check( StyleUsage.Counts( applied, BookStyles.Catalog( applied ) )[ "class:prose" ] == 3, "The panel's command did not apply the style: " + applied.GetDocumentSource( "book.xhtml" ) );
            Check( StylesPanelCount( studio, "class:prose" ) == UiText.Format( UiText.StyleParagraphCount, 3 ) && StylesPanelCount( studio, BookStyles.BodyId ) == UiText.Format( UiText.StyleParagraphCount, bodyUses - 1 ),
                "The Styles panel did not follow the book's change" );
            studio.CloseTestSession();
        } );

        Test( "Style usage lists every use of each style, opens the chosen one in Design and refuses a use whose draft changed",
            () =>
        {
            var studio = OpenRevisionSource( StylesPanelChapter );
            Execute( studio, "view-design" );
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            IReadOnlyList<StyleUsageEntry>? shown = null;
            studio.DialogAnswers.StyleUsage = usage =>
            {
                shown = usage;
                return Task.FromResult<StyleUse?>( null );
            };
            Execute( studio, "style-usage" );
            var prose = shown?.Single( entry => entry.Style.Id == "class:prose" ).Uses ?? [];
            Check( prose.Select( use => use.BlockIndex ).SequenceEqual( [ 0, 1 ] ) && shown!.Single( entry => entry.Style.Id == BookStyles.QuoteId ).Uses.IsEmpty,
                "Style usage did not list the prose uses and the unused quote style" );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts && !studio.Session.CanUndo, "Cancelling style usage changed the book or its history" );

            studio.DialogAnswers.StyleUsage = usage => Task.FromResult<StyleUse?>( usage.Single( entry => entry.Style.Id == "class:prose" ).Uses[ 1 ] );
            Execute( studio, "style-usage" );
            Check( studio.State.ActivePath == "book.xhtml" && studio.StyleSelection is { Index: 1, Side: BookSide.Revision } && studio.GlobalStatus.Text == UiText.Format( UiText.StyleUseOpened, "book.xhtml", 2 ),
                $"Style usage did not open the chosen use: {studio.StyleSelection} / {studio.GlobalStatus.Text}" );

            studio.DialogAnswers.StyleUsage = usage =>
            {
                studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, "book.xhtml" ), StylesPanelChapter.Replace( "Alpha", "Changed" ) );
                return Task.FromResult<StyleUse?>( usage.Single( entry => entry.Style.Id == "class:prose" ).Uses[ 0 ] );
            };
            Execute( studio, "style-usage" );
            Check( studio.GlobalStatus.Text == UiText.StyleUsageContextChanged,
                "Style usage opened a use whose source changed after counting: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );

        // Issue #251: Remove unused styles offers only unreferenced user styles and removes the approved ones in one undoable
        // step, keeping styles with uncertain references unless approved. Issue #501 (TD-54): the answer that does not inspect
        // the offer takes it as a discard.
        Test( "Remove unused styles removes only approved unreferenced user styles in one undoable step and keeps uncertain ones unless approved",
            () =>
        {
            var studio = OpenRevisionSource( StylesPanelChapter );
            var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
            var other = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Other" );
            var used = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Used" );
            foreach ( var style in new[] { spare, other, used } )
            {
                Pump( studio.Session.ModifyStyleAsync( style ) );
            }

            Pump( studio.Session.ApplyStyleAsync( new ParagraphSelection( BookSide.Revision, "book.xhtml", 2, studio.Session.Open( BookSide.Revision, "book.xhtml" ).Revision ), used.Id ) );
            Pump( studio.RefreshLiveAsync() );
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            var undoDepth = studio.Session.HistoryCount;
            UnusedStyles? offered = null;
            studio.DialogAnswers.UnusedStyles = unused =>
            {
                offered = unused;
                return Task.FromResult<UnusedStyleRemoval?>( null );
            };
            Execute( studio, "remove-unused-styles" );
            Check( offered is { UncertainResources.IsEmpty: true } && offered.Styles.Select( style => style.Id ).Order().SequenceEqual( new[] { spare.Id, other.Id }.Order() ),
                "Remove unused styles did not offer exactly the unreferenced user styles" );
            Check( Preserved( book, baseline ) && studio.Session.HistoryCount == undoDepth, "Cancelling the removal changed the book or its history" );

            studio.DialogAnswers.UnusedStyles = _ => Task.FromResult<UnusedStyleRemoval?>( new( [ spare.Id ], false ) );
            Execute( studio, "remove-unused-styles" );
            var catalog = BookStyles.Catalog( studio.Session.Project.After! ).Select( style => style.Id ).ToArray();
            Check( !catalog.Contains( spare.Id ) && catalog.Contains( other.Id ) && catalog.Contains( used.Id ) && studio.Session.HistoryCount == undoDepth + 1
                && studio.GlobalStatus.Text == UiText.Format( UiText.UnusedStylesRemoved, 1 ),
                "Only the approved style was not removed in one step: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).Any( style => style.Id == spare.Id ), "Undo did not restore the removed style" );

            studio.CloseTestSession();
        } );

        // Issue #251: resources with uncertain references are named, and every style is kept unless the removal is approved.
        // Issue #501 (TD-54): the approving answer does not inspect the offer, so it is a discard.
        Test( "Remove unused styles names resources with uncertain references and preserves every style unless the removal is approved",
            () =>
        {
            var studio = OpenRevisionSource( StylesPanelChapter.Replace( "</head>", "<script type='text/javascript'>document.body.className = 'x';</script></head>" ) );
            var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
            Pump( studio.Session.ModifyStyleAsync( spare ) );
            var book = studio.Session.Project.After!;
            var unused = BookStyles.FindUnused( book );
            Check( unused is { UncertainResources: [ "book.xhtml" ] } && unused.Styles.Single().Id == spare.Id, "Scripted resources were not reported as uncertain references" );
            var dialog = new UnusedStylesDialog( unused );
            Check( !Find<CheckBox>( dialog, "UnusedStyle-" + spare.Id ).IsChecked.GetValueOrDefault() && !Find<Button>( dialog, "UnusedStylesRemove" ).IsEnabled
                && Find<TextBlock>( dialog, "UnusedStylesUncertain" ).Text!.Contains( "book.xhtml" ),
                "The dialog did not preserve styles with uncertain references by default" );
            dialog.Close();

            var baseline = Snapshot( book );
            var refused = false;
            try
            {
                BookStyles.RemoveUnused( book, [ spare.Id ], false );
            }
            catch ( BookOperationRefusedException )
            {
                refused = true;
            }

            Check( refused && Preserved( book, baseline ), "Uncertain references did not refuse an unapproved removal" );
            studio.DialogAnswers.UnusedStyles = _ => Task.FromResult<UnusedStyleRemoval?>( new( [ spare.Id ], true ) );
            Execute( studio, "remove-unused-styles" );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).All( style => style.Id != spare.Id ), "An approved removal with uncertain references did not remove the style" );
            studio.CloseTestSession();
        } );

        Test( "Find instances lists only elements carrying the selected style's class, in the live draft, and opens one without losing the draft",
            () =>
        {
            const string alike = "<p style='font-style: italic'>Looks like prose.</p>";
            var studio = OpenRevisionSource( StylesPanelChapter.Replace( "<p>Plain paragraph.</p>", alike + "<p>Plain paragraph.</p>" ) );
            Execute( studio, "view-design" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft.Replace( "<p>Plain paragraph.</p>", "<p>Inserted first.</p><p class='prose'>Drafted prose.</p><p>Plain paragraph.</p>" );
            studio.Session.UpdateDraft( buffer, draft );
            Pump( studio.RefreshLiveAsync() );
            studio.SelectParagraph( buffer, 0 );
            Pump( studio.RefreshLiveAsync() );
            var baseline = Snapshot( studio.Session.Project.After! );
            var undoDepth = studio.Session.HistoryCount;
            IReadOnlyList<StyleUsageEntry>? offered = null;
            studio.DialogAnswers.StyleUsage = usage =>
            {
                offered = usage;
                return Task.FromResult<StyleUse?>( usage.Single().Uses.Last() );
            };
            Execute( studio, "find-style-instances" );
            var instances = offered?.Single().Uses ?? [];
            Check( offered?.Single().Style.Id == "class:prose" && instances.Select( use => use.BlockIndex ).SequenceEqual( [ 0, 1, 4 ] ) && instances.All( use => !use.Excerpt.Contains( "Looks like" ) ),
                "Find instances did not list exactly the drafted class members: " + string.Join( "; ", instances ) );
            Check( buffer.Draft == draft && buffer.Modified && studio.StyleSelection is { Index: 4 } && Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth,
                $"Opening an instance lost the draft or did not reach it: {studio.StyleSelection}" );

            studio.DialogAnswers.StyleUsage = _ => Task.FromResult<StyleUse?>( null );
            Execute( studio, "find-style-instances" );
            Check( buffer.Draft == draft && studio.StyleSelection is { Index: 4 }, "Cancelling Find instances moved the selection or changed the draft" );
            studio.CloseTestSession();
        } );

        // Issue #246: renaming a style keeps its identity and selector and leaves every spine document unchanged. Issue #500
        // (TD-53): the documents are compared as ordered path and source entries through SameEntries, with the same result.
        Test( "Rename style keeps the style's identity and selector across every spine file, refuses collisions and book classes, and undoes in one step",
            () =>
        {
            var ( studio, lead ) = OpenWithUserStyle( "Lead" );
            Pump( studio.Session.ApplyStyleAsync( new ParagraphSelection( BookSide.Revision, "book.xhtml", 2, studio.Session.Open( BookSide.Revision, "book.xhtml" ).Revision ), lead.Id ) );
            Pump( studio.RefreshLiveAsync() );
            Dictionary<string, string> Documents() => studio.Session.Project.After!.AllDocuments.ToDictionary( document => document.Path, document => studio.Session.Project.After!.GetDocumentSource( document.Path ) );
            var documents = Documents();
            var baseline = Snapshot( studio.Session.Project.After! );
            var undoDepth = studio.Session.HistoryCount;
            NamedStyle? asked = null;
            studio.DialogAnswers.RenameStyle = style =>
            {
                asked = style;
                return Task.FromResult<string?>( null );
            };
            Execute( studio, "rename-style:" + lead.Id );
            Check( asked?.Id == lead.Id && Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth, "Cancelling the rename changed the book" );

            var body = BookStyles.DisplayName( BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == BookStyles.BodyId ) );
            studio.DialogAnswers.RenameStyle = _ => Task.FromResult<string?>( body.ToUpperInvariant() );
            Execute( studio, "rename-style:" + lead.Id );
            Check( studio.GlobalStatus.Text!.Contains( Vipl.BookProof.Core.Localization.ErrorText.Format( Vipl.BookProof.Core.Localization.ErrorText.StyleNameAlreadyUsed, body.ToUpperInvariant() ) )
                && Preserved( studio.Session.Project.After!, baseline ),
                "A name collision was not refused: " + studio.GlobalStatus.Text );
            Execute( studio, "rename-style:class:prose" );
            Check( studio.GlobalStatus.Text!.Contains( Vipl.BookProof.Core.Localization.ErrorText.Format( Vipl.BookProof.Core.Localization.ErrorText.BookClassStylesCannotBeRenamed, "prose" ) )
                && Preserved( studio.Session.Project.After!, baseline ),
                "A book class was renamed: " + studio.GlobalStatus.Text );

            studio.DialogAnswers.RenameStyle = _ => Task.FromResult<string?>( " Opening paragraph " );
            Execute( studio, "rename-style:" + lead.Id );
            var renamed = BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == lead.Id );
            Check( renamed.Name == "Opening paragraph" && renamed.ClassName == lead.ClassName && renamed.Selector == lead.Selector && studio.Session.HistoryCount == undoDepth + 1
                && SameEntries( Documents(), documents ) && studio.GlobalStatus.Text == UiText.Format( UiText.StyleRenamed, "Opening paragraph", lead.Selector ),
                "The rename changed the style's identity, a document or more than one history step: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Id == lead.Id ).Name == "Lead", "Undo did not restore the old name" );
            studio.CloseTestSession();
        } );

        Test( "Replace style changes only the chosen class on matched elements, keeps other classes and inline styles, and refuses scopes with drafts",
            () =>
        {
            const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Replace</title><style>.prose { font-style: italic; }</style></head><body>"
                + "<p class='prose extra' style='color: red'>Alpha <span class='prose'>inline</span> words.</p><p class='prose'>Beta paragraph.</p><p>Plain paragraph.</p></body></html>";
            var studio = OpenRevisionSource( chapter );
            var lead = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" );
            Pump( studio.Session.ModifyStyleAsync( lead ) );
            Pump( studio.RefreshLiveAsync() );
            var baseline = Snapshot( studio.Session.Project.After! );
            var linked = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var undoDepth = studio.Session.HistoryCount;
            StyleReplacementPreview? previewed = null;
            studio.DialogAnswers.StyleReplacement = preview =>
            {
                previewed = preview( "class:prose", lead.Id, "book.xhtml" );
                return Task.FromResult<StyleReplacementChoice?>( null );
            };
            Execute( studio, "replace-style" );
            Check( previewed is { Replaced: 2, DraftConflicts.IsEmpty: true } && previewed.Matches.Single( match => !match.Replaced ).Tag == "span",
                "The preview did not match the two paragraphs and keep the inline span: " + string.Join( "; ", previewed?.Matches ?? [] ) );
            Check( Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth, "Cancelling the replacement changed the book" );

            studio.DialogAnswers.StyleReplacement = _ => Task.FromResult<StyleReplacementChoice?>( new( "class:prose", lead.Id, "book.xhtml" ) );
            Execute( studio, "replace-style" );
            var source = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var replaced = System.Xml.Linq.XDocument.Parse( source ).Descendants().Where( element => element.Name.LocalName is "p" or "span" ).ToArray();
            string? Classes( int index ) => ( string? ) replaced[ index ].Attribute( "class" );
            Check( Classes( 0 ) == "extra " + lead.ClassName && ( string? ) replaced[ 0 ].Attribute( "style" ) == "color: red" && Classes( 1 ) == "prose" && Classes( 2 ) == lead.ClassName
                && studio.Session.HistoryCount == undoDepth + 1 && studio.GlobalStatus.Text == UiText.Format( UiText.StyleReplaced, 2, "prose", "Lead" ),
                $"The replacement did not change exactly the matched classes: {source} / {studio.GlobalStatus.Text}" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == linked, "Undo did not restore the replaced classes" );

            var buffer = ReviseDraft( studio, "Beta", "Drafted" );
            var blocked = studio.Session.PreviewStyleReplacement( "class:prose", lead.Id, null );
            Check( blocked.DraftConflicts.SequenceEqual( [ "book.xhtml" ] ), "A pending draft in the scope was not reported" );
            studio.DialogAnswers.StyleReplacement = _ => Task.FromResult<StyleReplacementChoice?>( new( "class:prose", lead.Id, null ) );
            Execute( studio, "replace-style" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == linked && buffer.Draft.Contains( "Drafted" ) && buffer.Modified
                && studio.GlobalStatus.Text!.Contains( Vipl.BookProof.Core.Localization.ErrorText.Format( Vipl.BookProof.Core.Localization.ErrorText.StyleReplacementBlockedByDrafts, "book.xhtml" ) ),
                "A replacement went through a document with a pending draft: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );

        Test( "Merge styles proposes only same-tag look-alikes, moves the merged references to the survivor and removes the merged definition in one step",
            () =>
        {
            var ( studio, lead ) = OpenWithUserStyle( "Lead" );
            var copy = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead copy" );
            Pump( studio.Session.ModifyStyleAsync( copy ) );
            foreach ( var ( style, index ) in new[] { ( lead, 0 ), ( copy, 2 ) } )
            {
                Pump( studio.Session.ApplyStyleAsync( new ParagraphSelection( BookSide.Revision, "book.xhtml", index, studio.Session.Open( BookSide.Revision, "book.xhtml" ).Revision ), style.Id ) );
            }

            Pump( studio.RefreshLiveAsync() );
            var baseline = Snapshot( studio.Session.Project.After! );
            var undoDepth = studio.Session.HistoryCount;
            ImmutableArray<ImmutableArray<NamedStyle>> offered = [];
            StyleMergePreview? previewed = null;
            studio.DialogAnswers.StyleMerge = ( candidates, preview ) =>
            {
                offered = candidates;
                previewed = preview( lead.Id, [ copy.Id ] );
                return Task.FromResult<StyleMergeChoice?>( null );
            };
            Execute( studio, "merge-styles" );
            var group = offered.Single( candidate => candidate.Any( style => style.Id == lead.Id ) );
            Check( group.Any( style => style.Id == copy.Id ) && group.All( style => style.Tag == lead.Tag ) && offered.All( candidate => candidate.Select( style => style.Tag ).Distinct().Count() == 1 ),
                "Merge candidates mixed tags or missed the look-alike style" );
            Check( previewed is { Replaced: 1 } && previewed.Removed.Single().Id == copy.Id && Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth,
                "The merge preview was wrong or cancelling changed the book" );

            studio.DialogAnswers.StyleMerge = ( _, _ ) => Task.FromResult<StyleMergeChoice?>( new( lead.Id, [ copy.Id ] ) );
            Execute( studio, "merge-styles" );
            var book = studio.Session.Project.After!;
            var counts = StyleUsage.Counts( book, BookStyles.Catalog( book ) );
            Check( counts[ lead.Id ] == 2 && BookStyles.Catalog( book ).All( style => style.Id != copy.Id ) && studio.Session.HistoryCount == undoDepth + 1
                && studio.GlobalStatus.Text == UiText.Format( UiText.StylesMerged, 1, "Lead", 1 ),
                "The merge did not move the reference and remove the copy in one step: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( Preserved( studio.Session.Project.After!, baseline ), "Undo did not restore the merged style" );
            studio.CloseTestSession();
        } );

        Test( "Export style library writes the checked definitions to the picked path and leaves the book and destination intact on cancel or a denied write",
            () =>
        {
            var ( studio, lead ) = OpenWithUserStyle( "Lead" );
            var baseline = Snapshot( studio.Session.Project.After! );
            var path = Path.Combine( TempDirectory, "styles" + StyleLibrary.FileExtension );
            File.Delete( path );
            IReadOnlyList<NamedStyle>? offered = null;
            studio.DialogAnswers.StyleExport = styles =>
            {
                offered = styles;
                return Task.FromResult<ImmutableArray<string>?>( null );
            };
            Execute( studio, "export-styles" );
            Check( offered is not null && offered.Any( style => style.Id == lead.Id ) && !File.Exists( path ), "Cancelling the style choice wrote a library" );

            studio.DialogAnswers.StyleExport = _ => Task.FromResult<ImmutableArray<string>?>( [ lead.Id, BookStyles.BodyId ] );
            studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( null );
            Execute( studio, "export-styles" );
            Check( !File.Exists( path ), "Cancelling the picker wrote a library" );

            studio.Files.SavePath = ( _, pattern ) =>
            {
                Check( pattern == "*" + StyleLibrary.FileExtension, "The picker did not offer the style library type" );
                return Task.FromResult<string?>( path );
            };
            studio.Files.WriteStyleLibrary = ( _, _ ) => throw new IOException( "Simulated style library denial" );
            Execute( studio, "export-styles" );
            Check( !File.Exists( path ) && studio.GlobalStatus.Text!.Contains( "Simulated style library denial" ), "A denied write did not report its failure: " + studio.GlobalStatus.Text );

            studio.Files.WriteStyleLibrary = null;
            Execute( studio, "export-styles" );
            var library = StyleLibrary.Parse( File.ReadAllText( path ) );
            var catalog = BookStyles.Catalog( studio.Session.Project.After! );
            Check( library.Styles.Select( style => style.Id ).SequenceEqual( catalog.Where( style => style.Id is var id && ( id == lead.Id || id == BookStyles.BodyId ) ).Select( style => style.Id ) )
                && library.Styles.All( style => style.Css == catalog.Single( entry => entry.Id == style.Id ).Css ) && Preserved( studio.Session.Project.After!, baseline ) && !studio.Session.HasDrafts,
                "The exported library did not hold the checked definitions or the export changed the book" );
            studio.CloseTestSession();
        } );

        Test( "Import style library previews collisions, imports the chosen mapping in one step and leaves every definition on invalid input or cancel",
            () =>
        {
            var ( studio, lead ) = OpenWithUserStyle( "Lead" );
            var path = Path.Combine( TempDirectory, "import" + StyleLibrary.FileExtension );
            var changed = lead with
            {
                Properties = new()
                {
                    [ CssProperties.FontSize ] = "1.3em"
                }
            };
            var accent = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Accent" );
            studio.Files.Pick = ( _, patterns ) =>
            {
                Check( patterns.SequenceEqual( [ "*" + StyleLibrary.FileExtension ] ), "The picker did not offer style libraries" );
                return Task.FromResult<string?>( path );
            };
            var baseline = Snapshot( studio.Session.Project.After! );
            var undoDepth = studio.Session.HistoryCount;
            File.WriteAllText( path, "{ \"version\": 1, \"styles\": [ { \"id\": \"\" } ] }" );
            Execute( studio, "import-styles" );
            Check( studio.GlobalStatus.Text!.Contains( Vipl.BookProof.Core.Localization.ErrorText.TheStyleLibraryCannotBeRead ) || studio.GlobalStatus.Text.Contains( Vipl.BookProof.Core.Localization.ErrorText.Format( Vipl.BookProof.Core.Localization.ErrorText.StyleNameAndIdLimits, BookStyles.MaximumNameLength ) ),
                "An invalid library was not refused: " + studio.GlobalStatus.Text );
            Check( Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth, "An invalid library changed the book" );

            File.WriteAllText( path, StyleLibrary.Serialize( [ changed, accent ] ) );
            ImmutableArray<StyleImportEntry> offered = [];
            studio.DialogAnswers.StyleImport = entries =>
            {
                offered = entries;
                return Task.FromResult<ImmutableArray<StyleImportAction>?>( null );
            };
            Execute( studio, "import-styles" );
            Check( offered.Length == 2 && offered[ 0 ] is { Collides: true, CanReplace: true, DefaultAction: StyleImportAction.Copy } && offered[ 0 ].Actions.Contains( StyleImportAction.Replace )
                && offered[ 1 ] is { Collides: false, DefaultAction: StyleImportAction.Add },
                "The import preview did not report the collision" );
            Check( Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == undoDepth, "Cancelling the import changed the book" );

            studio.DialogAnswers.StyleImport = _ => Task.FromResult<ImmutableArray<StyleImportAction>?>( [ StyleImportAction.Replace, StyleImportAction.Add ] );
            Execute( studio, "import-styles" );
            var catalog = BookStyles.Catalog( studio.Session.Project.After! );
            var replaced = catalog.Single( style => style.Id == lead.Id );
            Check( replaced.ClassName == lead.ClassName && replaced.Properties.GetValueOrDefault( CssProperties.FontSize ) == "1.3em" && catalog.Any( style => style.Id == accent.Id )
                && studio.Session.HistoryCount == undoDepth + 1 && studio.GlobalStatus.Text == UiText.Format( UiText.StylesImported, 2, Path.GetFileName( path ) ),
                "The chosen mapping was not imported in one step: " + studio.GlobalStatus.Text );

            studio.DialogAnswers.StyleImport = _ => Task.FromResult<ImmutableArray<StyleImportAction>?>( [ StyleImportAction.Copy, StyleImportAction.Skip ] );
            Execute( studio, "import-styles" );
            var copy = BookStyles.Catalog( studio.Session.Project.After! ).Single( style => style.Name == "Lead (2)" );
            Check( copy.Id != lead.Id && copy.ClassName != lead.ClassName && copy.Properties.GetValueOrDefault( CssProperties.FontSize ) == "1.3em", "A colliding definition was not added as a separate copy" );
            Execute( studio, "undo" );
            Execute( studio, "undo" );
            Check( Preserved( studio.Session.Project.After!, baseline ), "Undo did not restore the definitions before the imports" );
            studio.CloseTestSession();
        } );
    }
}
