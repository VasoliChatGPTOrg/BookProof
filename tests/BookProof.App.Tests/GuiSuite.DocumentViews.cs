using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void DocumentViewOwnership()
    {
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
                Check( current != retired && current.Text == draft && current is { SelectionStart: 1, SelectionLength: 3 } );
                var retainedText = retired.Text;
                studio.Session.UpdateDraft( buffer, draft + "<!-- current -->" );
                Check( current.Text == buffer.Draft && retired.Text == retainedText );
                var version = studio.Session.ChangeVersion;
                retired.Text = "<html>stale event</html>";
                Check( buffer.Draft == draft + "<!-- current -->" && studio.Session.ChangeVersion == version && current.Text == buffer.Draft && buffer.Error is not null == invalid );
                Execute( studio, "view-code" );
            }
            Check( Preserved( studio.Session.Project.Before!, originalBytes ) );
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
            Check( buffer is { Draft: "<html", Error: not null } && studio.Session.ChangeVersion == version && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text == "<html" );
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
            var studio = OpenBooks( original, revision, "edit" );
            studio.ActivateBookSource( BookSide.Revision, path );
            Execute( studio, "current-html", "view-design" );

            var paragraph = Paragraph( word );
            var start = paragraph.Editor.Text!.IndexOf( word, StringComparison.Ordinal );
            paragraph.OpenEditor( start, start + word.Length );
            studio.UpdateLayout();
            var presenter = paragraph.Editor.GetVisualDescendants().OfType<DesignParagraphPresenter>().Single();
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

            var destination = Path.Combine( TempDirectory, "rich-design.epub" );
            Pump( studio.ExportRevisionToAsync( destination ) );
            var reading = Book.LoadAsync( destination );
            Pump( reading );
            var content = reading.GetAwaiter().GetResult().FindDocument( path )!.Dom;
            Check( content.GetElementById( wordId ) is { LocalName: HtmlTags.Emphasis, TextContent: replacement, ParentElement.Id: "issue" } );
            Check( content.GetElementById( "ref1" )?.GetAttribute( MarkupAttributes.Href ) == "#note1", "Export lost the footnote reference" );
            Check( content.GetElementById( "page2" ) is not null, "Export lost the page marker" );
            Check( Preserved( original, originalBytes ), "Revision editing changed the Original" );
            return;

            EditableDesignParagraph Paragraph( string text ) => studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>()
                .Single( candidate => candidate.Tag is DocumentLocation { Side: BookSide.Revision, Path: path } && candidate.Editor.Text?.Contains( text ) == true );

            bool HasEmphasis( string text ) => presenter.TextLayout.TextLines.SelectMany( line => line.TextRuns ).OfType<ShapedTextRun>()
                .Any( run => run.Text.Span.Contains( text, StringComparison.Ordinal ) && run.Properties.Typeface is { Weight: FontWeight.Bold, Style: FontStyle.Italic } );
        } );

        Test( "Source folding analysis runs without StudioWindow and rejects superseded or disposed work",
            () =>
        {
            var themeHost = new Border();
            var editor = new TextEditor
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
            using var features = new SourceEditorFeatures( themeHost, editor, view, SourceGrammar.Xml, () => current, () => notifications ++, TimeSpan.FromMilliseconds( runtime.Options.Timing.SourceAnalysisMilliseconds ) );
            Pump( features.UpdateNow() );
            Check( features.HasCurrentAnalysis && features.Manager!.AllFoldings.Any() && notifications == 1 );
            var previous = features.UpdateNow();
            editor.Text = "<root><broken>";
            var latest = features.UpdateNow();
            Pump( Task.WhenAll( previous, latest ) );
            Check( features is { HasCurrentAnalysis: false, AnalysisError: not null } && !features.Manager!.AllFoldings.Any() );
            current = false;
            editor.Text = "<root/>";
            var before = notifications;
            Pump( features.UpdateNow() );
            Check( notifications == before && features is { HasCurrentAnalysis: false, AnalysisError: null } );
            current = true;
            var pending = features.UpdateNow();
            before = notifications;
            features.Dispose();
            Pump( pending );
            Check( notifications == before && !features.HasCurrentAnalysis );
        } );
    }
}
