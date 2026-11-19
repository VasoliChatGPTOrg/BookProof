using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

internal sealed partial class GuiSuite
{
    private void DocumentViewOwnership()
    {
        Test( "Rendered resources retire independently before attachment and failed construction cleans up",
            () =>
        {
            var views = new DocumentViews();
            var releases = new List<BookSide>();
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Text</p></body></html>";
            var original = new SourceBuffer( BookSide.Original, "same.xhtml", source, true );
            var revision = new SourceBuffer( BookSide.Revision, "same.xhtml", source, false );
            var updates = 0;
            Control Build( SourceBuffer buffer )
            {
                var editor = new AvaloniaEdit.TextEditor()
                {
                    Text = buffer.Draft
                };
                views[ buffer.Side ].Editors[ buffer.Path ] = editor;
                var design = views[ buffer.Side ].OpenDesign( buffer, null );
                design.Blocks.Add( 0, new TextBlock() );
                views[ buffer.Side ].DesignScroll = new ScrollViewer();
                views[ buffer.Side ].CodeScroll = new ScrollViewer();
                void Changed( object? sender, EventArgs args ) => updates ++;
                buffer.Changed += Changed;
                views.Register( () =>
                {
                    buffer.Changed -= Changed;
                    releases.Add( buffer.Side );
                } );
                return editor;
            }
            var originalHost = views.Render( BookSide.Original, () => Build( original ) );
            var originalEditor = views[ original.Side ].Editors[ original.Path ];
            var originalModel = views[ original.Side ].SourceModel( original, null );
            var revisionHost = views.Render( BookSide.Revision, () => Build( revision ) );
            var revisionPane = views[ revision.Side ];
            var preview = revisionPane.OpenDesign( revision, null );
            var replacement = revisionPane.OpenDesign( revision, null );
            revisionPane.ReleaseDesign( preview );
            Check( !preview.IsOpen && replacement.IsCurrent && revisionPane.HasCurrentDesign( revision ) );
            var revisionModel = revisionPane.SourceModel( revision, null );
            Check( ReferenceEquals( revisionModel, views[ revision.Side ].SourceModel( revision, null ) ) );
            var workspaceReleases = 0;
            views.Register( () => workspaceReleases ++ );
            var failed = false;
            try
            {
                views.Render( BookSide.Revision, () =>
                {
                    Build( revision );
                    throw new InvalidDataException( "Construction probe" );
                } );
            }
            catch ( InvalidDataException )
            {
                failed = true;
            }
            revision.Update( "<html" );
            Check( failed && !replacement.IsOpen && updates == 0 && revision.Error is not null && revision.Draft == "<html" );
            Check( revisionHost.Content is null && releases.SequenceEqual( new[] { BookSide.Revision, BookSide.Revision } ) && workspaceReleases == 0 );
            Check( views[ BookSide.Original ].Host == originalHost && views.IsCurrent( original, originalEditor ) && ReferenceEquals( originalModel, views[ original.Side ].SourceModel( original, null ) ) );
            Check( views[ BookSide.Revision ].Host is null && views[ BookSide.Revision ].CodeScroll is null && views[ BookSide.Revision ].Editors.Count == 0 && !views[ BookSide.Revision ].DesignBlocks.Any() && views[ BookSide.Revision ].DesignScroll is null && !views[ BookSide.Revision ].HasDesign( revision.Path ) );
            Check( !ReferenceEquals( revisionModel, views[ revision.Side ].SourceModel( revision, null ) ) );
            views.Clear();
            views.Clear();
            Check( originalHost.Content is null && !views.Editors.Any() && releases.Count == 3 && releases[ 2 ] == BookSide.Original && workspaceReleases == 1 );
        } );

        Test( "Retired Code controls cannot replace current valid or invalid drafts and no longer follow buffer changes",
            () =>
        {
            var studio = StartupDemo();
            var originalBytes = Snapshot( studio.Session.Project.Before! );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            foreach ( var invalid in new[] { false, true } )
            {
                var retired = studio.Views[ buffer.Side ].Editors[ buffer.Path ];
                var draft = invalid ? "<html" : buffer.Draft + "<!-- active draft -->";
                studio.Session.UpdateDraft( buffer, draft );
                retired.Select( 1, 3 );
                Execute( studio, "view-split" );
                var current = studio.Views[ buffer.Side ].Editors[ buffer.Path ];
                Check( current != retired && current.Text == draft && current.SelectionStart == 1 && current.SelectionLength == 3 );
                var retainedText = retired.Text;
                studio.Session.UpdateDraft( buffer, draft + "<!-- current -->" );
                Check( current.Text == buffer.Draft && retired.Text == retainedText );
                var version = studio.Session.ChangeVersion;
                retired.Text = "<html>stale event</html>";
                Check( buffer.Draft == draft + "<!-- current -->" && studio.Session.ChangeVersion == version && current.Text == buffer.Draft && ( buffer.Error is not null ) == invalid );
                Execute( studio, "view-code" );
            }
            Check( Preserved( studio.Session.Project.Before!, originalBytes ) );
            studio.CloseTestSession();
        } );

        Test( "Retired Design controls cannot replace an invalid Code draft after view replacement",
            () =>
        {
            var studio = StartupDemo();
            var retired = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().First( editor => editor.Parent is Grid { Tag: DocumentLocation { Side: BookSide.Revision, Path: "book.xhtml" } } );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, "<html" );
            var version = studio.Session.ChangeVersion;
            retired.Text = "Stale paragraph edit";
            Dispatcher.UIThread.RunJobs();
            Check( buffer.Draft == "<html" && buffer.Error is not null && studio.Session.ChangeVersion == version && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text == "<html" );
            studio.CloseTestSession();
        } );

        Test( "Rich Design editing keeps inline typography while typing and preserves XHTML through Code and EPUB export",
            () =>
        {
            const string path = "book.xhtml";
            const string word = "error";
            const string wordId = "word";
            const string replacement = "грешка";
            const string markup = """<strong id="issue">OCR <em id="word">error</em></strong>""";
            var original = NavigationBook();
            var originalBytes = Snapshot( original );
            var revision = NavigationBook();
            var source = revision.GetDocumentSource( path ).Replace( "OCR error", markup );
            Pump( revision.ReplaceDocumentSourceAsync( path, source ) );
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
            studio.ActivateBookSource( BookSide.Revision, path );
            Execute( studio, "current-html", "view-design" );

            EditableDesignParagraph Paragraph( string text ) => studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>()
                .Single( paragraph => paragraph.Tag is DocumentLocation { Side: BookSide.Revision, Path: path } && paragraph.Editor.Text?.Contains( text ) == true );
            var paragraph = Paragraph( word );
            var start = paragraph.Editor.Text!.IndexOf( word, StringComparison.Ordinal );
            paragraph.OpenEditor( start, start + word.Length );
            studio.UpdateLayout();
            var presenter = paragraph.Editor.GetVisualDescendants().OfType<DesignParagraphPresenter>().Single();
            bool HasEmphasis( string text ) => presenter.TextLayout.TextLines.SelectMany( line => line.TextRuns ).OfType<ShapedTextRun>()
                .Any( run => run.Text.Span.Contains( text, StringComparison.Ordinal ) && run.Properties.Typeface is { Weight: FontWeight.Bold, Style: FontStyle.Italic } );
            Check( paragraph.Editor.IsKeyboardFocusWithin && HasEmphasis( word ), "Entering the editor lost inline emphasis" );
            Check( paragraph.Editor.SelectedText == word, "Entering the editor lost the selection" );
            studio.KeyTextInput( replacement );
            studio.UpdateLayout();
            Check( HasEmphasis( replacement ), "Typing lost inline emphasis" );

            var buffer = studio.Session.Open( BookSide.Revision, path );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ path ];
            Check( code.Text == buffer.Draft, "Code did not show the current draft" );
            var emphasis = XName.Get( HtmlTags.Emphasis, XmlNamespaces.Xhtml );
            var editedWord = XDocument.Parse( code.Text )
                .Descendants( emphasis )
                .SingleOrDefault( element => ( string? ) element.Attribute( MarkupAttributes.Id ) == wordId );
            Check( editedWord?.Value == replacement, "The edited word lost its emphasis in XHTML" );

            Execute( studio, "view-design" );
            var displayedWord = Paragraph( replacement ).Display.Inlines!.OfType<Run>().SingleOrDefault( run => run.Text == replacement );
            Check( displayedWord is { FontWeight: FontWeight.Bold, FontStyle: FontStyle.Italic }, "Design lost the edited word's typography" );

            var destination = Path.Combine( temp, "rich-design.epub" );
            Pump( studio.ExportRevisionToAsync( destination ) );
            var reading = Book.LoadAsync( destination );
            Pump( reading );
            var content = reading.GetAwaiter().GetResult().FindDocument( path )!.Dom;
            Check( content.GetElementById( wordId ) is { LocalName: HtmlTags.Emphasis, TextContent: replacement, ParentElement.Id: "issue" } );
            Check( content.GetElementById( "ref1" )?.GetAttribute( MarkupAttributes.Href ) == "#note1", "Export lost the footnote reference" );
            Check( content.GetElementById( "page2" ) is not null, "Export lost the page marker" );
            Check( Preserved( original, originalBytes ), "Revision editing changed the Original" );
            studio.CloseTestSession();
        } );

        Test( "Source folding analysis runs without StudioWindow and rejects superseded or disposed work",
            () =>
        {
            var themeHost = new Border();
            var editor = new AvaloniaEdit.TextEditor()
            {
                Text = "<root>\n  <section>\n    <p>Text</p>\n  </section>\n</root>"
            };
            var view = new DocumentViewState
            {
                SourceFolding = true,
                SourceMatchBrackets = true
            };
            var current = true;
            var notifications = 0;
            using var runtime = StudioRuntime.Create();
            using var features = new SourceEditorFeatures( themeHost, editor, view, SourceGrammar.Xml, () => current, () => notifications ++, runtime.Options.Timing );
            Pump( features.UpdateNow() );
            Check( features.HasCurrentAnalysis && features.Manager!.AllFoldings.Any() && notifications == 1 );
            var previous = features.UpdateNow();
            editor.Text = "<root><broken>";
            var latest = features.UpdateNow();
            Pump( Task.WhenAll( previous, latest ) );
            Check( !features.HasCurrentAnalysis && features.AnalysisError is not null && !features.Manager!.AllFoldings.Any() );
            current = false;
            editor.Text = "<root/>";
            var before = notifications;
            Pump( features.UpdateNow() );
            Check( notifications == before && !features.HasCurrentAnalysis && features.AnalysisError is null );
            current = true;
            var pending = features.UpdateNow();
            before = notifications;
            features.Dispose();
            Pump( pending );
            Check( notifications == before && !features.HasCurrentAnalysis );
        } );
    }
}
