using System.Xml.Linq;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;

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
            Check( editor.SelectedText == "ćžšđЉЊЋ", "The cross-inline selection changed when editing began" );

            var clipboard = studio.Clipboard!;
            KeyStroke( studio, Key.C, RawInputModifiers.Control, PhysicalKey.C, "c" );
            var copied = clipboard.TryGetTextAsync();
            Pump( copied );
            Check( copied.GetAwaiter().GetResult() == editor.SelectedText, "Copy lost part of the selected Unicode text" );

            KeyStroke( studio, Key.X, RawInputModifiers.Control, PhysicalKey.X, "x" );
            WaitForUi( () => editor.Text == "Start čЏ finish." );
            var cut = clipboard.TryGetTextAsync();
            Pump( cut );
            Check( cut.GetAwaiter().GetResult() == "ćžšđЉЊЋ", "Cut lost part of the selected Unicode text" );

            Pump( clipboard.SetTextAsync( "Đorđe и Његош" ) );
            ( ( ScriptedClipboard ) studio.ClipboardService ).Read = () => new WorkspaceClipboard().ReadAsync( studio, CancellationToken.None );
            studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.MatchTargetStyle );
            KeyStroke( studio, Key.V, RawInputModifiers.Control, PhysicalKey.V, "v" );
            Pump( studio.CommandTask );
            paragraph = studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>()
                .Single( item => item.Tag is DocumentLocation { ElementId: "design-input" } );
            editor = paragraph.Editor;
            Check( editor.IsKeyboardFocusWithin && editor.Text == "Start čĐorđe и ЊегошЏ finish.", "Paste did not resume typing at the edited paragraph" );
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
            Check( source.Descendants( xhtml + HtmlTags.LineBreak ).Count() == 1, "Editing removed the line-break element" );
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
            var underline = Avalonia.Media.TextDecorations.Underline;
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
        var display = paragraph.Display;
        display.BringIntoView();
        studio.UpdateLayout();
        var shown = RenderedParagraphText( display );
        var shownOffset = shown.IndexOf( "Њ", StringComparison.Ordinal );
        var caret = display.TextLayout.HitTestTextPosition( shownOffset );
        var position = new Point( caret.X + 0.1, caret.Y + caret.Height / 2 );
        var pointer = display.TranslatePoint( position, studio )!.Value;
        studio.MouseDown( pointer, MouseButton.Left );
        studio.MouseUp( pointer, MouseButton.Left );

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
