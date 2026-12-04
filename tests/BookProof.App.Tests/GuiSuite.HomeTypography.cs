using System.Xml.Linq;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string TypographySource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>Say <em>hello</em> now</p></body></html>";

    /// <summary>The typography fixture in Code view with the caret before "hello".</summary>
    private ( StudioWindow Studio, AvaloniaEdit.TextEditor Code, string Source, int Start ) OpenHelloInCode()
    {
        var studio = OpenRevisionSource( TypographySource );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "hello", 0 );
        return ( studio, code, code.Text, code.CaretOffset );
    }

    /// <summary>Opens a text choice command and returns its choices with the pending operation.</summary>
    private static ( TextChoiceDialog Dialog, ComboBox Choices, Task Operation ) OpenTextChoices( StudioWindow studio, string command )
    {
        var ( dialog, operation ) = OpenTextDialog<TextChoiceDialog>( studio, command );
        return ( dialog, dialog.GetVisualDescendants().OfType<ComboBox>().Single(), operation );
    }

    private static void InsertTextChoice( StudioWindow studio, string command, int index )
    {
        var ( dialog, choices, operation ) = OpenTextChoices( studio, command );
        choices.SelectedIndex = index;
        InvokeTextDialogButton( dialog, UiText.Insert, operation );
    }

    /// <summary>Whether the only paragraph reads <paramref name="text"/> and its one child element holds <paramref name="inner"/>.</summary>
    private static bool ReplacedInsideElement( string xhtml, string text, string inner )
    {
        var paragraph = XDocument.Parse( xhtml ).Descendants().Single( element => element.Name.LocalName == "p" );
        return paragraph.Value == text && paragraph.Elements().Single().Value == inner;
    }

    private static void UndoRestores( StudioWindow studio, Func<bool> restored, string message )
    {
        Execute( studio, "undo" );
        Check( restored(), message );
    }

    private void HomeTypography()
    {
        Test( "Font size steps follow each unit's ladder, stay inside their limits and fall back to a relative size",
            () =>
        {
            ( string? Current, bool Larger, string Expected )[] cases =
            [
                ( "12pt", true, "14pt" ),
                ( "12pt", false, "11pt" ),
                ( "10.5pt", true, "11pt" ),
                ( "72pt", true, "72pt" ),
                ( "6pt", false, "6pt" ),
                ( "16px", true, "18px" ),
                ( "16px", false, "14px" ),
                ( "15px", true, "16px" ),
                ( "1em", true, "1.1em" ),
                ( "1.25rem", false, "1.15rem" ),
                ( "4em", true, "4em" ),
                ( "0.5em", false, "0.5em" ),
                ( "100%", true, "110%" ),
                ( "50%", false, "50%" ),
                ( null, true, "1.1em" ),
                ( "inherit", false, "0.9em" ),
                ( "medium", true, "1.1em" )
            ];
            foreach ( var ( current, larger, expected ) in cases )
            {
                var stepped = FontSizeSteps.Step( current, larger );
                Check( stepped == expected, $"{current ?? "no size"} {( larger ? "larger" : "smaller" )} gave {stepped}, expected {expected}" );
            }
        } );

        Test( "Dash variants name nine characters with their code points and insert the chosen one as one undoable step",
            () =>
        {
            var ( studio, code, source, start ) = OpenHelloInCode();
            new SourceSelection( start, start + "hello".Length ).Restore( code, true );
            var ( dialog, choices, command ) = OpenTextChoices( studio, "dash-variants" );
            var captions = choices.Items.OfType<ViewChoice<string>>().Select( choice => choice.Caption ).ToArray();
            string[] codePoints = [ "U+002D", "U+2010", "U+2011", "U+2012", "U+2013", "U+2014", "U+2015", "U+2212", "U+00AD" ];
            Check( captions.Length == 9 && codePoints.Zip( captions ).All( pair => pair.Second.Contains( pair.First, StringComparison.Ordinal ) ),
                "The dash choices do not name the nine code points: " + string.Join( " | ", captions ) );
            Check( captions[ ^ 1 ].Contains( UiText.InvisibleCharacter, StringComparison.Ordinal ), "The soft hyphen is not labelled as invisible" );
            choices.SelectedIndex = 6;
            InvokeTextDialogButton( dialog, UiText.Insert, command );
            Check( ReplacedInsideElement( code.Text, "Say ― now", "―" ), "The horizontal bar did not replace the selection inside its markup: " + code.Text );
            UndoRestores( studio, () => code.Text == source, "Undo did not restore the source exactly" );
            studio.CloseTestSession();
        } );

        Test( "A quotation pair wraps a reversed selection inside its markup, an empty caret gets the pair around it and each is one undoable step",
            () =>
        {
            var ( studio, code, source, start ) = OpenHelloInCode();
            new SourceSelection( start + "hello".Length, start ).Restore( code, true );
            var ( dialog, choices, command ) = OpenTextChoices( studio, "quote-pairs" );
            Check( choices.Items.Count == SourceQuotes.Pairs.Length && SourceQuotes.Pairs.Length == 9, "The picker does not offer the nine pairs" );
            choices.SelectedIndex = 2;
            InvokeTextDialogButton( dialog, UiText.Insert, command );
            Check( code.Text.Contains( "<em>„hello“</em>", StringComparison.Ordinal ), "The low-high pair did not wrap the selected text inside its element: " + studio.GlobalStatus.Text + " / " + code.Text );
            UndoRestores( studio, () => code.Text == source, "Undo did not restore the wrapped source exactly" );

            new SourceSelection( start, start ).Restore( code, true );
            InsertTextChoice( studio, "quote-pairs", 4 );
            Check( code.Text.Contains( "<em>«»hello</em>", StringComparison.Ordinal ) && code.CaretOffset == start + 1, $"An empty caret did not end between the marks: {code.CaretOffset - start} in {code.Text}" );

            new SourceSelection( code.CaretOffset, code.CaretOffset ).Restore( code, true );
            ( dialog, _, command ) = OpenTextChoices( studio, "quote-pairs" );
            InvokeTextDialogButton( dialog, UiText.Cancel, command );
            Check( code.Text.Contains( "<em>«»hello</em>", StringComparison.Ordinal ), "Cancelling the picker changed the source" );
            studio.CloseTestSession();
        } );

        Test( "Small caps and font size steps format only the selected text through managed classes and undo exactly",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = Sample( "revision.epub" );
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TypographySource ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-design" );
            var baseline = Snapshot( studio.Session.Project.After! );

            void SelectHello()
            {
                var paragraph = InlineParagraph( studio );
                paragraph.Display.Focus();
                paragraph.Display.SelectionStart = "Say ".Length;
                paragraph.Display.SelectionEnd = "Say hello".Length;
            }
            bool Styled( string declaration )
            {
                var after = studio.Session.Project.After!;
                return after.StylesheetPaths.Any( path => Book.Decode( after.Resources[ path ] ).Contains( declaration, StringComparison.Ordinal ) );
            }

            bool CharactersKept() => XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) ).Descendants().Single( element => element.Name.LocalName == "p" ).Value == "Say hello now";

            SelectHello();
            Execute( studio, "small-caps" );
            Check( Styled( "font-variant-caps: small-caps;" ), "Small caps were not written as a managed rule: " + studio.GlobalStatus.Text );
            Check( CharactersKept(),
                "Small caps changed the characters" );

            // Design shows the selection in small capitals, the command shows the state and its second use removes them.
            Pump( studio.RefreshLiveAsync() );
            bool Shown() => InlineParagraph( studio ).Display.Inlines!.OfType<Run>().Any( run => run.Text == "hello" && run.FontFeatures?.Any( feature => feature.Tag == "smcp" ) == true );
            Avalonia.Controls.Primitives.ToggleButton State() => studio.Commands[ "small-caps" ].OfType<Avalonia.Controls.Primitives.ToggleButton>().First();
            Check( Shown(), "Design does not render the small capitals" );
            SelectHello();
            Settle( studio );
            Check( State().IsChecked == true, "The command does not show small caps as on for the selection" );
            var exported = Path.Combine( TempDirectory, "small-caps.epub" );
            Pump( studio.ExportRevisionToAsync( exported ) );
            var reread = Task.Run( () => Book.LoadAsync( exported ) ).GetAwaiter().GetResult();
            Check( reread.StylesheetPaths.Any( path => Book.Decode( reread.Resources[ path ] ).Contains( "font-variant-caps: small-caps;", StringComparison.Ordinal ) ), "The exported EPUB lost the small caps rule" );
            SelectHello();
            Execute( studio, "small-caps" );
            Pump( studio.RefreshLiveAsync() );
            Check( !Styled( "font-variant-caps: small-caps;" ) && !Shown(), "The second use did not remove small caps: " + studio.GlobalStatus.Text );
            SelectHello();
            Settle( studio );
            Check( State().IsChecked != true, "The command still shows small caps as on" );
            Execute( studio, "undo" );
            UndoRestores( studio, () => Preserved( studio.Session.Project.After!, baseline ), "Undo did not remove small caps exactly" );

            SelectHello();
            Execute( studio, "font-size-increase" );
            Check( Styled( "font-size: 1.1em;" ), "A larger size relative to the inherited one was not written: " + studio.GlobalStatus.Text );

            // The size choice shows the stepped size, and the next step continues from it on the same range instead of nesting another one.
            string Paragraph() => XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) ).Descendants().Single( element => element.Name.LocalName == "p" ).ToString( SaveOptions.DisableFormatting );
            int Spans() => XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) ).Descendants().Count( element => element.Name.LocalName == "span" );
            Pump( studio.RefreshLiveAsync() );
            SelectHello();
            Settle( studio );
            var size = Find<ComboBox>( studio, "StudioFontSize" );
            Check( size.SelectedItem as string == "1.1em", "The size choice does not show the stepped size: " + size.SelectedItem );
            var wrapped = Spans();
            Execute( studio, "font-size-increase" );
            Check( Styled( "font-size: 1.2em;" ) && Spans() == wrapped, $"The second step did not continue on the same range: {Paragraph()}" );

            // A selection that mixes the stepped text with plain text has no single size; a step still formats it without changing characters.
            Pump( studio.RefreshLiveAsync() );
            var mixed = InlineParagraph( studio );
            mixed.Display.Focus();
            mixed.Display.SelectionStart = 0;
            mixed.Display.SelectionEnd = "Say hello now".Length;
            Settle( studio );
            Check( size.SelectedItem is null, "A mixed selection shows one size: " + size.SelectedItem );
            Execute( studio, "font-size-decrease" );
            Check( CharactersKept(),
                "A step on a mixed selection changed the characters: " + studio.GlobalStatus.Text );
            Execute( studio, "undo", "undo" );
            UndoRestores( studio, () => Preserved( studio.Session.Project.After!, baseline ), "Undo did not remove the font size step exactly" );
            studio.CloseTestSession();
        } );
    }
}
