using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.View.TestFixtures;
using Xunit;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #409 and #654. Recheck the editor and the exact buffer after asynchronous document navigation.
    [ Fact( DisplayName = "Problems selects only a matching draft in the original session" ) ]
    public async Task RejectsReplacedDiagnosticTargets()
    {
        var session = await CodeSession();
        var replacement = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        var source = buffer.Draft;
        Assert.Equal( source, replacement.Open( BookSide.Revision, Path ).Draft );
        var offset = source.IndexOf( "After", StringComparison.Ordinal );
        var diagnostic = new SourceDiagnostic( offset, 5, 1, offset + 1, "test", "After" );
        var row = new SourceDiagnosticRow( buffer, source, diagnostic, false );
        var findings = new SourceFindings( source, [ diagnostic ], false );
        Assert.True( row.IsCurrent( session, current => SourceLint.Current( current, findings ) ) );
        Assert.False( row.IsCurrent( session, _ => [] ) );
        await RunViewAsync( () =>
        {
            var editor = new TextEditor
            {
                Text = source
            };
            Assert.False( row.TrySelect( replacement, editor ) );
            Assert.True( row.TrySelect( session, editor ) );
            Assert.Equal( "After", editor.SelectedText );
            editor.Text = "other";
            Assert.False( row.TrySelect( session, editor ) );
            editor.Text = source;
            session.UpdateDraft( buffer, "<html" );
            Assert.False( row.TrySelect( session, editor ) );
            Assert.NotNull( buffer.Diagnostic );
            Assert.Equal( buffer.Diagnostic, Assert.Single( SourceLint.Current( buffer, findings ) ) );
        } );
    }

    // Issue #410 (0e51d657f): the package, NCX and SVG resources of a book are colored as XML, a plain text file is not. Moved here from
    // GuiSuite.MixedSourceSyntax (#667).
    [ Fact( DisplayName = "Resource grammar recognizes EPUB XML media types and leaves plain text plain" ) ]
    public void ChoosesGrammarByMediaType()
    {
        foreach ( var mediaType in new[]
        {
            "application/oebps-package+xml", "application/x-dtbncx+xml", "image/svg+xml", "application/xml", "text/xml"
        } )
        {
            Assert.Equal( ( mediaType, SourceGrammar.Xml ), ( mediaType, GrammarOf( "resource", mediaType ) ) );
        }
        Assert.Equal( SourceGrammar.PlainText, GrammarOf( "notes.txt", "text/plain" ) );
        return;

        static SourceGrammar GrammarOf( string path, string mediaType ) =>
            SourceEditingSession.GrammarFor( new( path, ResourceGroup.Other, mediaType, 0, null, true, false ) );
    }

    // #654, #578 and #579. A split or floating Code view can close before its owner changes theme.
    [ Fact( DisplayName = "Source colors follow the theme only while the Code view is attached" ) ]
    public Task ReleasesSourceThemeWithEditor()
    {
        return RunViewAsync( () =>
        {
            var owner = new Window
            {
                RequestedThemeVariant = ThemeVariant.Light
            };
            foreach ( var role in SourceSyntax.Roles )
            {
                owner.Resources[ "Studio.Syntax." + role ] = Brushes.Black;
            }
            var editor = new TextEditor();
            var releases = new List<Action>();
            SourceEditorTheme.Attach( owner, editor, SourceGrammar.Xml, releases.Add );
            var light = editor.SyntaxHighlighting;
            Assert.NotNull( light );
            owner.Resources[ "Studio.Syntax.Keyword" ] = Brushes.Red;
            owner.RequestedThemeVariant = ThemeVariant.Dark;
            var dark = editor.SyntaxHighlighting;
            Assert.NotSame( light, dark );
            Assert.Single( releases )();
            owner.Resources[ "Studio.Syntax.Keyword" ] = Brushes.Black;
            owner.RequestedThemeVariant = ThemeVariant.Light;
            Assert.Same( dark, editor.SyntaxHighlighting );
            owner.Close();
        } );
    }

    // #667. Every independently selected case installs the module styles on the Avalonia dispatcher.
    private static Task RunViewAsync( Action verify ) => RunViewAsync( verify, () => [ new SourceEditingModule().CreateStyles() ] );

    private static Task RunViewAsync( Action verify, Func<IStyle[]> themes )
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( SourceEditingSuite ).Assembly );
        return ui.Dispatch( () =>
        {
            var styles = Application.Current!.Styles;
            var installed = themes();
            styles.AddRange( installed );
            try
            {
                verify();
            }
            finally
            {
                styles.RemoveAll( installed );
            }
        },
            TestContext.Current.CancellationToken );
    }

    // #654 and #647. Keep the original Studio dock check and exercise draft ownership without a window.
    [ Fact( DisplayName = "The source tool detaches the previous draft and follows the replacement session" ) ]
    public async Task RebindsEditorDraft()
    {
        var initialSession = await CodeSession();
        var nextSession = await CodeSession();
        await RunViewAsync( () =>
        {
            var session = initialSession;
            var original = session.Open( BookSide.Revision, Path );
            var panel = new SourceToolPanel( () => session, _ => null );
            panel.Show( original );
            var saved = original.Draft;
            session = nextSession;
            var replacement = session.Open( BookSide.Revision, Path );
            panel.Show( replacement );
            panel.Editor.Text = "<p>unfinished";
            Assert.True( original.Draft == saved && replacement.Draft == panel.Editor.Text );
            panel.Show( null );
            Assert.True( panel.Editor.IsReadOnly && panel.Editor.Text.Length == 0 );
        } );
    }

    // #654 and #667: GuiSuite.AttributeChecks keeps Studio integration. These original dialog assertions run with SourceEditing.
    [ Fact( DisplayName = "The attributes dialog edits, removes and adds attributes and yields the written attributes when unchanged" ) ]
    public async Task EditsAttributes()
    {
        await RunViewAsync( () =>
        {
            // #649: The dialog must find its sizing resources even when Studio is absent.
            Assert.True( StudioLayout.Number( "SourceTagDialog.Width" ) > 0 );
            var target = new AttributeTarget( "book.xhtml", 0, "p", [ new( "id", "first" ), new( "class", "body-text" ) ] );
            using var view = new AttributesDialog( new( target, [ "id", "class", "title", "lang" ] ) );
            var dialog = ViewTestHost.Show( view, view.Names );
            Assert.True( view.Candidate().SequenceEqual( target.Attributes )
                && dialog.FindControl<TextBox>( "AttributeValue0" ) is { Text: "first" }
                && dialog.FindControl<ComboBox>( "AttributeNewName" )!.ItemsSource!.Cast<string>().SequenceEqual( new[] { "lang", "title" } ),
                "The dialog did not show the written attributes and the permitted additions" );
            dialog.FindControl<TextBox>( "AttributeValue0" )!.Text = "second";
            dialog.FindControl<CheckBox>( "AttributeRemove1" )!.IsChecked = true;
            dialog.FindControl<ComboBox>( "AttributeNewName" )!.SelectedItem = "title";
            dialog.FindControl<TextBox>( "AttributeNewValue" )!.Text = "Opening";
            Assert.True( view.Candidate().SequenceEqual( new ElementAttribute[] { new( "id", "second" ), new( "title", "Opening" ) } ), "The dialog did not return the edited, removed and added attributes" );
            dialog.Close();
        } );
    }

    // #654 and #677. The Code surface works without Formatting. The Full menu stays in GuiSuite.LanguageAndSource.
    [ Fact( DisplayName = "Code keeps its own actions when the host omits formatting" ) ]
    public async Task IndependentlyOffersSourceActions()
    {
        await RunViewAsync( () =>
        {
            var menu = SourceContextMenu.Create( new TextEditor(), SourceGrammar.Xml, _ =>
            {
            }, () =>
            {
            }, _ => null, _ =>
            {
            }, [] );
            var labels = menu.Items.OfType<MenuItem>().Select( item => item.Header as string ).ToList();
            var paste = labels.IndexOf( ControlsText.PasteWithOptions );
            Assert.True( paste >= 0 && labels[ paste + 1 ] == SourceEditingText.SourceCompleteXhtmlMenu );
            Assert.True( labels.Contains( SourceEditingText.GoToMatchingXMLTag ) && !labels.Contains( SourceEditingText.SourceMatchCssBracketMenu ) );
        } );
    }

    // #654 and #681: a panel refresh preserves an exact row without firing another navigation.
    [ Fact( DisplayName = "Refreshing source diagnostics keeps the same selection and drops a replaced buffer" ) ]
    public async Task RetainsDiagnosticsSelection()
    {
        await RunViewAsync( () =>
        {
            var visits = 0;
            var panel = new SourceDiagnosticsPanel( new NameScope(), _ => visits ++ );
            var buffer = new SourceBuffer( BookSide.Revision, Path, "<p>", false );
            var diagnostic = new SourceDiagnostic( 0, 3, 1, 1, "xml", "Unclosed tag" );
            panel.Refresh( [ buffer ], _ => [ diagnostic ] );
            var list = panel.Content.Children.OfType<ListBox>().Single();
            list.SelectedIndex = 0;
            panel.Refresh( [ buffer ], _ => [ diagnostic ] );
            Assert.True( panel.Content.IsVisible && list.SelectedIndex == 0 && visits == 1 );
            panel.Refresh( [ new SourceBuffer( BookSide.Revision, Path, buffer.Draft, false ) ], _ => [ diagnostic ] );
            Assert.True( list.SelectedItem is null && visits == 1 );
            panel.Refresh( [], _ => [] );
            Assert.False( panel.Content.IsVisible );
        } );
    }
}
