using System.Xml.Linq;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void DesignInput()
    {
        Test( "Design typing debounces draft analysis and retains the editor focus and unapplied source",
            () =>
        {
            var ( studio, buffer, paragraph ) = OpenDesignInput();
            paragraph.OpenEditor( 0, 0 );
            var editor = paragraph.Editor;
            var book = studio.Session.Project.After!;
            var committed = book.GetDocumentSource( buffer.Path );
            editor.Text += " First";
            var first = studio.DraftReviewTask;
            editor.Text += " Latest";
            Check( !ReferenceEquals( first, studio.DraftReviewTask ), "New typing did not replace the pending analysis" );
            Pump( studio.DraftReviewTask );
            var preview = studio.CurrentDraftReview ?? throw new InvalidOperationException( "The current draft was not analyzed" );
            Check( preview.Version == studio.Session.ChangeVersion );
            var scope = Find<TextBlock>( studio, "StudioValidationScope" );
            Check( scope.Text?.Contains( ValidationStatusText.DraftSummary( preview ), StringComparison.Ordinal ) == true );
            Check( editor.IsKeyboardFocusWithin && editor.Text!.EndsWith( " First Latest", StringComparison.Ordinal ) );
            Check( book.GetDocumentSource( buffer.Path ) == committed && buffer.Modified );

            studio.Session.UpdateDraft( buffer, "<html" );
            Check( studio.CurrentDraftReview is null, "Invalid source retained an analysis for an older draft" );
            Check( buffer.Error is not null && buffer.Draft == "<html" );
            studio.CloseTestSession();
        } );

        Test( "Design types at a single click inside styled text beyond a rendered line break", CheckDesignPointerTyping );
        Test( "The Home list buttons apply one semantic list to a native multi-paragraph selection", CheckDesignListRange );
        Test( "Design pointer selection spans blocks in reverse, copies text and replaces the range atomically", CheckCrossBlockDesignSelection );
        Test( "A Design drag held below the pane scrolls it, extends the range into the revealed blocks and stops at release", CheckDesignDragAutoscroll );
        Test( "Design Backspace and Delete join sibling paragraphs and retain the referenced anchor", CheckDesignParagraphMerge );
        Test( "Design Enter respects an ordered list and creates a paragraph after a heading", CheckContextualDesignEnter );
        Test( "Design Enter splits nested markup and Shift-Enter inserts an editable semantic break", CheckDesignParagraphKeys );

        Test( "Design edits a cross-inline selection using clipboard and Serbian IME input",
            () =>
        {
            var ( studio, buffer, paragraph ) = OpenDesignInput();
            var display = paragraph.Display;
            display.Focus();
            var shown = RenderedParagraphText( display );
            display.SelectionStart = shown.IndexOf( "ć", StringComparison.Ordinal );
            display.SelectionEnd = shown.IndexOf( "Џ", StringComparison.Ordinal );
            KeyStroke( studio, Key.F2, RawInputModifiers.None, PhysicalKey.F2, null );
            var editor = paragraph.Editor;
            Check( editor.IsKeyboardFocusWithin, "F2 did not enter the paragraph editor" );
            Check( editor.SelectedText == "ćžšđ\nЉЊЋ", "The cross-inline selection changed when editing began" );

            var clipboard = studio.Clipboard!;
            KeyStroke( studio, Key.C, TextBoxCommandKey, PhysicalKey.C, "c" );
            var copied = clipboard.TryGetTextAsync();
            Pump( copied );
            Check( copied.GetAwaiter().GetResult() == editor.SelectedText, "Copy lost part of the selected Unicode text" );

            KeyStroke( studio, Key.X, TextBoxCommandKey, PhysicalKey.X, "x" );
            WaitForUi( () => editor.Text == "Start čЏ finish." );
            var cut = clipboard.TryGetTextAsync();
            Pump( cut );
            Check( cut.GetAwaiter().GetResult()?.Replace( "\r\n", "\n", StringComparison.Ordinal ) == "ćžšđ\nЉЊЋ", "Cut lost part of the selected Unicode text" );

            Pump( clipboard.SetTextAsync( "Đorđe и Његош" ) );
            ( ( ScriptedClipboard ) studio.ClipboardService ).Read = () => new WorkspaceClipboard().ReadAsync( studio, CancellationToken.None );
            studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.MatchTargetStyle );
            KeyStroke( studio, Key.V, TextBoxCommandKey, PhysicalKey.V, "v" );
            Pump( studio.CommandTask );
            paragraph = studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>()
                .Single( item => item.Tag is DocumentLocation { ElementId: "design-input" } );
            editor = paragraph.Editor;
            Check( editor is { IsKeyboardFocusWithin: true, Text: "Start čĐorđe и ЊегошЏ finish." }, "Paste did not resume typing at the edited paragraph" );
            var pastedStrong = XDocument.Parse( buffer.Draft ).Descendants( XName.Get( HtmlTags.Strong, XmlNamespaces.Xhtml ) ).Single();
            Check( pastedStrong.Value == "čĐorđe и Његош", "Paste crossed the strong span and line-break boundary" );

            var request = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            editor.RaiseEvent( request );
            var client = request.Client ?? throw new InvalidOperationException( "The Design editor has no text input method client" );
            var draft = buffer.Draft;
            client.SetPreeditText( "ђ", 1 );
            var presenter = editor.GetVisualDescendants().OfType<DesignParagraphPresenter>().Single();
            Check( presenter.PreeditText == "ђ", "The editor did not display the composition" );
            Check( buffer.Draft == draft, "Uncommitted composition changed the XHTML draft" );
            studio.KeyTextInput( "ђ" );
            WaitForUi( () => buffer.Draft.Contains( 'ђ' ) );
            Check( string.IsNullOrEmpty( presenter.PreeditText ), "The committed composition remained in the editor" );

            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            Check( code.Text == buffer.Draft, "Code did not show the input edits" );
            XNamespace xhtml = XmlNamespaces.Xhtml;
            var source = XDocument.Parse( code.Text );
            Check( source.Descendants( xhtml + HtmlTags.Strong ).Single().Value == "čĐorđe и Његошђ", "Editing changed the strong span" );
            Check( source.Descendants( xhtml + HtmlTags.Emphasis ).Single().Value == "Џ", "Editing changed the remaining emphasis" );
            Check( !source.Descendants( xhtml + HtmlTags.LineBreak ).Any(), "Cut left the selected line-break element in the paragraph" );
            studio.CloseTestSession();
        } );

        Test( "Generated styled properties keep shared identity, typed defaults and template-bound values",
            () =>
        {
            Check( ReferenceEquals( DesignParagraphPresenter.InlineStylesProperty, DesignParagraphTextBox.InlineStylesProperty ), "The presenter registered separate inline styles" );
            Check( ReferenceEquals( DesignParagraphTextBox.TextDecorationsProperty, TextBlock.TextDecorationsProperty )
                && ReferenceEquals( DesignParagraphPresenter.TextDecorationsProperty, TextBlock.TextDecorationsProperty ), "Text decorations lost the TextBlock property identity" );
            Check( new DesignParagraphPresenter().InlineStyles is { Count: 0 }, "Inline styles lost their empty default" );

            var ( studio, _, paragraph ) = OpenDesignInput();
            paragraph.OpenEditor( 0, 0 );
            studio.UpdateLayout();
            var editor = ( DesignParagraphTextBox ) paragraph.Editor;
            var presenter = editor.GetVisualDescendants().OfType<DesignParagraphPresenter>().Single();
            Check( editor.InlineStyles.Count > 0 && ReferenceEquals( presenter.InlineStyles, editor.InlineStyles ), "The template did not pass inline styles to the presenter" );
            var underline = TextDecorations.Underline;
            editor.TextDecorations = underline;
            editor.InlineStyles = [];
            studio.UpdateLayout();
            Check( ReferenceEquals( presenter.TextDecorations, underline ) && presenter.InlineStyles.Count == 0, "Local values did not reach the presenter" );
            studio.CloseTestSession();
        } );
    }

    private void CheckDesignPointerTyping()
    {
        var ( studio, buffer, paragraph ) = OpenDesignInput();
        ClickDesignText( studio, paragraph.Display, "Њ" );

        var editor = paragraph.Editor;
        Check( editor.IsKeyboardFocusWithin, "A single click did not focus the paragraph editor" );
        var offset = editor.Text!.IndexOf( "Њ", StringComparison.Ordinal );
        Check( editor.CaretIndex == offset && editor.SelectionStart == editor.SelectionEnd, "The click missed the insertion position" );
        studio.KeyTextInput( " " );
        studio.KeyTextInput( "ново " );
        Execute( studio, "view-split" );
        XNamespace xhtml = XmlNamespaces.Xhtml;
        var draft = XDocument.Parse( buffer.Draft );
        Check( draft.Descendants( xhtml + HtmlTags.Emphasis ).Single().Value == "Љ ново ЊЋЏ" );
        Check( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].Text == buffer.Draft );
        studio.CloseTestSession();
    }

    private void CheckDesignParagraphKeys()
    {
        const string paragraphSource = """<p id="typing" class="text" lang="en"><em id="unique">Alphabeta</em></p>""";
        const string source = """<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Keys</title></head><body>""" + paragraphSource + "</body></html>";
        var ( studio, buffer ) = OpenDesignChapter( source );
        var paragraph = DesignParagraphWithId( studio, "typing" );
        ClickDesignText( studio, paragraph.Display, "beta" );
        KeyStroke( studio, Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null );
        WaitForUi( () => buffer.Draft.Contains( "Alpha<br/>beta", StringComparison.Ordinal ) && DesignParagraphWithId( studio, "typing" ).Editor.IsKeyboardFocusWithin );
        var lineEditor = DesignParagraphWithId( studio, "typing" ).Editor;
        Check( lineEditor.Text == "Alpha\nbeta" && lineEditor.CaretIndex == "Alpha\n".Length );
        studio.KeyTextInput( "Next " );
        WaitForUi( () => buffer.Draft.Contains( "Alpha<br/>Next beta", StringComparison.Ordinal ) );

        PressDesignEnter( studio, buffer, "Next </em></p><p" );
        XNamespace xhtml = XmlNamespaces.Xhtml;
        var paragraphs = XDocument.Parse( buffer.Draft ).Descendants( xhtml + HtmlTags.Paragraph ).ToArray();
        Check( paragraphs.Length == 2 && paragraphs[ 0 ].Descendants( xhtml + HtmlTags.LineBreak ).Count() == 1 );
        Check( paragraphs[ 1 ].Attribute( "class" )?.Value == "text" && paragraphs[ 1 ].Attribute( "lang" )?.Value == "en" );
        Check( paragraphs[ 1 ].Attribute( "id" ) is null && paragraphs[ 1 ].Element( xhtml + HtmlTags.Emphasis )?.Attribute( "id" ) is null );
        Check( paragraphs[ 1 ].Value == "beta" );
        Execute( studio, "undo" );
        Check( buffer.Draft.Contains( "Alpha<br/>Next beta", StringComparison.Ordinal ) );
        studio.CloseTestSession();
    }

    private void CheckContextualDesignEnter()
    {
        const string source = """<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Contexts</title></head><body><h2 id="heading">Heading</h2><ol start="4"><li id="item">OneTwo</li></ol></body></html>""";
        var ( studio, buffer ) = OpenDesignChapter( source );
        ClickDesignText( studio, DesignParagraphWithId( studio, "item" ).Display, "Two" );
        PressDesignEnter( studio, buffer, "</li><li >Two" );
        studio.KeyTextInput( "Next " );
        WaitForUi( () => buffer.Draft.Contains( "<li >Next Two</li>", StringComparison.Ordinal ) );

        var heading = DesignParagraphWithId( studio, "heading" );
        var headingEnd = heading.Editor.Text!.Length;
        heading.OpenEditor( headingEnd, headingEnd );
        Check( heading.Editor.IsKeyboardFocusWithin && heading.Editor.CaretIndex == headingEnd, "The caret did not reach the end of the heading." );
        PressDesignEnter( studio, buffer, "</h2><p></p>" );
        studio.KeyTextInput( "Body" );
        WaitForUi( () => buffer.Draft.Contains( "</h2><p>Body</p>", StringComparison.Ordinal ) );
        Execute( studio, "view-split" );
        Check( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].Text == buffer.Draft );
        studio.CloseTestSession();
    }

    private void CheckDesignParagraphMerge()
    {
        const string source = """<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Merge</title></head><body><blockquote><p id="left"><em>Alpha</em></p><p id="right"><strong>Beta</strong></p></blockquote><p><a href="#right">Jump</a></p></body></html>""";
        var ( studio, buffer ) = OpenDesignChapter( source );
        var caret = DesignParagraphWithId( studio, "right" );
        ClickDesignText( studio, caret.Display, "Beta" );
        KeyStroke( studio, Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null );
        const string joined = """<p id="left"><em>Alpha</em><span id="right"></span><strong>Beta</strong></p>""";
        WaitForUi( () => buffer.Draft.Contains( joined, StringComparison.Ordinal ) && DesignParagraphWithId( studio, "left" ).Editor.IsKeyboardFocusWithin );
        studio.KeyTextInput( "!" );
        WaitForUi( () => buffer.Draft.Contains( "<em>Alpha!</em>", StringComparison.Ordinal ) );
        Execute( studio, "undo", "undo" );
        Check( buffer.Draft == source );

        caret = DesignParagraphWithId( studio, "left" );
        ClickDesignText( studio, caret.Display, "Alpha" );
        KeyStroke( studio, Key.End, RawInputModifiers.None, PhysicalKey.End, null );
        KeyStroke( studio, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null );
        WaitForUi( () => buffer.Draft.Contains( joined, StringComparison.Ordinal ) );
        Execute( studio, "undo", "redo", "view-split" );
        Check( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].Text == buffer.Draft );
        Check( buffer.Draft.Contains( joined, StringComparison.Ordinal ) && buffer.Draft.Contains( "href=\"#right\"", StringComparison.Ordinal ) );
        studio.CloseTestSession();
    }

    private void CheckCrossBlockDesignSelection()
    {
        const string source = """<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Range</title></head><body><p id="first">Alpha<em>Beta</em></p><p>Middle</p><p id="last">Last<strong>Tail</strong></p></body></html>""";
        var studio = OpenRevisionSource( source );
        Execute( studio, "current-html", "continuous", "view-design" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var before = buffer.Draft;
        var first = DesignParagraphWithId( studio, "first" ).Display;
        var last = DesignParagraphWithId( studio, "last" ).Display;
        DragDesignText( studio, last, "Tail", first, "Beta" );
        var range = studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection;
        Check( range is { Direction: SelectionDirection.Backward, Anchor.ElementId: "last", Active.ElementId: "first" },
            $"The backward drag produced {range}." );
        Check( first.SelectedText == "Beta" && last.SelectedText == "Last" );

        Execute( studio, "copy" );
        var copy = studio.Clipboard!.TryGetTextAsync();
        Pump( copy );
        Check( copy.GetAwaiter().GetResult()?.Replace( "\r\n", "\n", StringComparison.Ordinal ) == "Beta\nMiddle\nLast" );
        studio.KeyTextInput( " joined " );
        WaitForUi( () => buffer.Draft.Contains( " joined ", StringComparison.Ordinal ) );
        XNamespace xhtml = XmlNamespaces.Xhtml;
        var merged = XDocument.Parse( buffer.Draft ).Descendants( xhtml + HtmlTags.Paragraph ).Single();
        Check( merged.Value == "Alpha joined Tail" && merged.Descendants( xhtml + HtmlTags.Strong ).Single().Value == "Tail" );
        Execute( studio, "view-split" );
        Check( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].Text == buffer.Draft );
        Execute( studio, "undo" );
        Check( buffer.Draft == before );
        studio.CloseTestSession();
    }

    private void CheckDesignDragAutoscroll()
    {
        var paragraphs = string.Concat( Enumerable.Range( 1, DesignAutoscrollParagraphs ).Select( index => $"<p id=\"p{index}\">Paragraph {index}</p>" ) );
        var studio = OpenRevisionSource( $"""<html xmlns="http://www.w3.org/1999/xhtml"><head><title>Scroll</title></head><body>{paragraphs}</body></html>""" );
        Execute( studio, "current-html", "continuous", "view-design" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var before = buffer.Draft;
        var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;

        var start = DesignTextPoint( studio, DesignParagraphWithId( studio, "p1" ).Display, "Paragraph" );
        studio.MouseDown( start, MouseButton.Left );
        var below = new Point( start.X, scroll.TranslatePoint( new Point( 0, scroll.Bounds.Height + 2 ), studio )!.Value.Y );
        studio.MouseMove( below );
        var reached = Range()?.Active.BlockIndex ?? 0;
        WaitForUi( () => scroll.Offset.Y >= scroll.Viewport.Height && Range()?.Active.BlockIndex > reached,
            () => $"offset {scroll.Offset.Y:0} of viewport {scroll.Viewport.Height:0}, range {Range()}" );
        Check( Range() is { Anchor.ElementId: "p1", Direction: SelectionDirection.Forward }, $"The scrolled drag produced {Range()}." );

        studio.MouseUp( below, MouseButton.Left );
        var released = scroll.Offset.Y;
        var range = Range();
        PumpFramesFor( DesignAutoscrollReleaseObservation );
        Check( scroll.Offset.Y == released && Range() == range && buffer.Draft == before,
            $"The drag kept scrolling after release: {released:0} → {scroll.Offset.Y:0}" );
        studio.CloseTestSession();
        return;

        DocumentSelection? Range() => studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection;
    }

    /// <summary>Enough paragraphs that the Design pane scrolls well beyond one viewport.</summary>
    private const int DesignAutoscrollParagraphs = 120;

    /// <summary>How long a released drag is watched for further scrolling, many autoscroll ticks.</summary>
    private static readonly TimeSpan DesignAutoscrollReleaseObservation = DragAutoscroll.TickInterval * 8;

    private void CheckDesignListRange()
    {
        const string source = """<html xmlns="http://www.w3.org/1999/xhtml"><head><title>List</title></head><body><p id="first">One <em>item</em></p><p id="second">Two</p><p id="third">Third item</p><p id="after">After</p></body></html>""";
        var studio = OpenRevisionSource( source );
        Execute( studio, "current-html", "continuous", "view-design" );
        var first = DesignParagraphWithId( studio, "first" ).Display;
        var last = DesignParagraphWithId( studio, "third" ).Display;
        DragDesignText( studio, first, "item", last, "item" );

        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var selection = studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection;
        Check( selection is { Anchor.ElementId: "first", Active.ElementId: "third" }, $"The drag produced {selection}." );
        XNamespace xhtml = XmlNamespaces.Xhtml;
        PressListButton( "ordered-list" );
        CheckList( HtmlTags.OrderedList );
        PressListButton( "ordered-list" );
        Check( !XDocument.Parse( buffer.Draft ).Descendants( xhtml + HtmlTags.ListItem ).Any() );
        PressListButton( "list" );
        CheckList( HtmlTags.UnorderedList );
        Execute( studio, "undo", "redo" );
        CheckList( HtmlTags.UnorderedList );
        studio.CloseTestSession();
        return;

        void PressListButton( string command )
        {
            var button = studio.Commands[ command ].OfType<ToggleButton>().First( item => item.IsEffectivelyVisible );
            button.Focus();
            button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
        }

        void CheckList( string tag )
        {
            var document = XDocument.Parse( buffer.Draft );
            var list = document.Descendants( xhtml + tag ).Single();
            var items = list.Elements( xhtml + HtmlTags.ListItem ).Select( item => item.Value ).ToArray();
            Check( items.SequenceEqual( [ "One item", "Two", "Third item" ] ), $"The list contains {string.Join( ", ", items )}." );
            Check( list.Descendants( xhtml + HtmlTags.Emphasis ).Single().Value == "item" && ( string? ) document.Descendants( xhtml + HtmlTags.Paragraph )
                .Last().Attribute( "id" ) == "after" );
        }
    }

    private ( StudioWindow Studio, SourceBuffer Buffer ) OpenDesignChapter( string source )
    {
        var studio = OpenRevisionSource( source );
        Execute( studio, "current-html", "view-design" );
        return ( studio, studio.Session.Open( BookSide.Revision, "book.xhtml" ) );
    }

    private static void PressDesignEnter( StudioWindow studio, SourceBuffer buffer, string result )
    {
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        WaitForUi( () => buffer.Draft.Contains( result, StringComparison.Ordinal ) &&
            studio.EditorHost.GetVisualDescendants().OfType<DesignParagraphTextBox>().Any( editor => editor.IsKeyboardFocusWithin ) );
    }

    private static void DragDesignText( StudioWindow studio, SelectableTextBlock first, string firstMarker, SelectableTextBlock last, string lastMarker )
    {
        var from = DesignTextPoint( studio, first, firstMarker );
        var to = DesignTextPoint( studio, last, lastMarker );
        studio.MouseDown( from, MouseButton.Left );
        studio.MouseMove( to );
        studio.MouseUp( to, MouseButton.Left );
    }

    private static void ClickDesignText( StudioWindow studio, SelectableTextBlock display, string marker )
    {
        var pointer = DesignTextPoint( studio, display, marker );
        studio.MouseDown( pointer, MouseButton.Left );
        studio.MouseUp( pointer, MouseButton.Left );
    }

    private static Point DesignTextPoint( StudioWindow studio, SelectableTextBlock display, string marker )
    {
        display.BringIntoView();
        studio.UpdateLayout();
        var offset = RenderedParagraphText( display ).IndexOf( marker, StringComparison.Ordinal );
        var caret = display.TextLayout.HitTestTextPosition( offset );
        return display.TranslatePoint( new Point( caret.X + display.Padding.Left + 0.1, caret.Y + display.Padding.Top + caret.Height / 2 ), studio )!.Value;
    }

    private static string RenderedParagraphText( SelectableTextBlock display ) =>
        display.Inlines?.Text ?? throw new InvalidOperationException( "The Design paragraph has no rendered text" );

    private ( StudioWindow Studio, SourceBuffer Buffer, EditableDesignParagraph Paragraph ) OpenDesignInput()
    {
        const string path = "book.xhtml";
        const string markup = """<p id="design-input">Start <strong>čćžšđ</strong><br/><em>ЉЊЋЏ</em> finish.</p>""";
        var revision = NavigationBook();
        var source = revision.GetDocumentSource( path ).Replace( "</body>", markup + "</body>" );
        Pump( revision.ReplaceDocumentSourceAsync( path, source ) );
        var studio = OpenRevision( revision );
        Execute( studio, "current-html", "view-design" );
        var paragraph = studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>()
            .Single( item => item.Tag is DocumentLocation { ElementId: "design-input" } );
        return ( studio, studio.Session.Open( BookSide.Revision, path ), paragraph );
    }
}
