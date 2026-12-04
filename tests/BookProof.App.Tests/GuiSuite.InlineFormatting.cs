using System.Xml.Linq;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void InlineFormatting()
    {
        foreach ( var mode in new[] { "view-design", "view-code" } )
        {
            foreach ( var ( command, format ) in new[]
            {
                ( "bold", InlineFormat.Bold ),
                ( "italic", InlineFormat.Italic ),
                ( "underline", InlineFormat.Underline ),
                ( "strikethrough", InlineFormat.Strikethrough ),
                ( "script-super", InlineFormat.Superscript ),
                ( "script-sub", InlineFormat.Subscript )
            } )
            {
                Test( $"{mode} toggles mixed {command} selections through the ribbon and shared draft history",
                    () => CheckInlineWorkflow( mode, command, format ) );
            }
        }
        Test( "A ribbon click formats the active Design editor selection in Split", () => CheckInlineWorkflow( "view-design", "bold", InlineFormat.Bold, split: true ) );
        Test( "A ribbon click formats the active Code selection in Split", () => CheckInlineWorkflow( "view-code", "italic", InlineFormat.Italic, split: true ) );

        // Issue #14 (EDIT-02): bold, italic, underline and strikethrough behave consistently for mixed selections; this
        // protects shortcuts that act on the active source while the Original and unrelated drafts stay untouched.
        Test( "Inline keyboard shortcuts use the active source and keep Original and unrelated drafts protected",
            () =>
        {
            var studio = StartupDemo();
            var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "OCR error", 0 );
            editor.Select( editor.CaretOffset, "OCR".Length );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            KeyStroke( studio, Key.U, CommandKey, PhysicalKey.U, "u" );
            Pump( studio.CommandTask );
            Check( InlineWordHasFormat( buffer.Draft, "OCR", InlineFormat.Underline ) );
            var revision = buffer.Draft;
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            Execute( studio, "view-code" );
            var original = studio.Views[ BookSide.Original ].Editors[ "original.html" ];
            original.Select( 0, 3 );
            original.TextArea.Focus();
            var source = original.Text;
            KeyStroke( studio, Key.B, CommandKey, PhysicalKey.B, "b" );
            Pump( studio.CommandTask );
            Check( original.Text == source && original.IsReadOnly && buffer.Draft == revision );
            Check( studio.SearchCommandsFor( "bold" ).Single( match => match.Id == "bold" ).DisabledReason is not null );
            studio.CloseTestSession();
        } );
    }

    private void CheckInlineWorkflow( string mode, string command, InlineFormat format, bool split = false )
    {
        var studio = OpenStudio( "edit" );
        var book = Sample( "revision.epub" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Formatting</title></head><body><p id='p'>Zero <b id='mark'>bold</b> and <i>italic</i> tail</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var original = Snapshot( book );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Execute( studio, split ? "view-split" : mode );
        ResizeStudio( studio, 1440 );
        SelectRibbonPage( studio, StudioRibbonTab.Home );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var logicalStart = "Zero ".Length;
        var logicalEnd = "Zero bold and italic".Length;
        var code = studio.Views[ BookSide.Revision ].Editors.GetValueOrDefault( buffer.Path );
        if ( mode == "view-code" )
        {
            var start = source.IndexOf( "bold</b>", StringComparison.Ordinal );
            var end = source.IndexOf( "italic</i>", StringComparison.Ordinal ) + "italic".Length;
            new SourceSelection( end, start ).Restore( code!, true );
        }
        else
        {
            var paragraph = InlineParagraph( studio );
            paragraph.Display.Focus();
            paragraph.Display.SelectionStart = logicalEnd;
            paragraph.Display.SelectionEnd = logicalStart;
            if ( split )
            {
                paragraph.OpenEditor( logicalEnd, logicalStart );
            }
        }
        var selection = studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection;
        var button = studio.Commands[ command ].OfType<Button>().First( candidate => candidate.IsEffectivelyVisible && candidate.GetVisualAncestors().Contains( studio.Ribbon ) );
        Check( button.Focus() );
        Dispatcher.UIThread.RunJobs();
        Check( studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection == selection );

        Check( button.IsEnabled, $"{command} is disabled for the selected {mode} text" );
        var middle = button.TranslatePoint( new Point( button.Bounds.Width / 2, button.Bounds.Height / 2 ), studio )!.Value;
        ClickAt( studio, middle );
        Pump( studio.CommandTask );
        var formatted = buffer.Draft;
        Check( formatted != source && buffer.Error is null && Preserved( book, original ) );
        Check( InlineWordHasFormat( formatted, "bold", format ) && InlineWordHasFormat( formatted, "italic", format ) );
        Check( !InlineWordHasFormat( formatted, "Zero", format ) && !InlineWordHasFormat( formatted, "tail", format ) );
        Check( studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection?.Direction == selection?.Direction );
        if ( mode == "view-code" )
        {
            Check( ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ buffer.Path ] ), "Formatting replaced the active Code control" );
        }
        else
        {
            var paragraph = InlineParagraph( studio );
            var runs = paragraph.Display.Inlines!.OfType<Run>().Where( run => run.Text is "bold" or " and " or "italic" ).ToArray();
            Check( runs.Length == 3 && runs.All( run => InlineRunHasFormat( run, format ) ) );
            paragraph.OpenEditor( logicalEnd, logicalStart );
            var editor = ( DesignParagraphTextBox ) paragraph.Editor;
            var spans = editor.InlineStyles.Where( span => span.Start < logicalEnd && span.End > logicalStart ).ToArray();
            Check( spans.Length == 3 && spans.All( span => InlineSpanHasFormat( span, format ) ), "The native editing text lost its inline formatting" );
        }

        Execute( studio, command );
        var removed = buffer.Draft;
        Check( buffer.Error is null && !InlineWordHasFormat( removed, "bold", format ) && !InlineWordHasFormat( removed, "italic", format ) );
        Check( XDocument.Parse( removed ).Descendants().Count( element => ( string? ) element.Attribute( "id" ) == "mark" ) == 1 );
        Execute( studio, "undo" );
        Check( buffer.Draft == formatted );
        Execute( studio, "redo" );
        Check( buffer.Draft == removed );
        Execute( studio, "apply-drafts" );
        Check( !buffer.Modified && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == removed );
        studio.CloseTestSession();
    }

    private static EditableDesignParagraph InlineParagraph( StudioWindow studio ) => studio.Views[ BookSide.Revision ].DesignBlocks
        .Select( entry => entry.Value ).OfType<EditableDesignParagraph>().Single();

    private static bool InlineWordHasFormat( string source, string word, InlineFormat format ) => XDocument.Parse( source ).DescendantNodes().OfType<XText>()
        .Where( text => text.Value.Contains( word, StringComparison.Ordinal ) )
        .Any( text => text.Ancestors().Any( element => InlineFormats.ForTag( element.Name.LocalName ) == format ) );

    private static bool InlineRunHasFormat( Run run, InlineFormat format ) => format switch
    {
        InlineFormat.Bold => run.FontWeight == FontWeight.Bold,
        InlineFormat.Italic => run.FontStyle == FontStyle.Italic,
        InlineFormat.Underline => run.TextDecorations?.Any( decoration => decoration.Location == TextDecorationLocation.Underline ) == true,
        InlineFormat.Superscript => run.BaselineAlignment == BaselineAlignment.Superscript,
        InlineFormat.Subscript => run.BaselineAlignment == BaselineAlignment.Subscript,
        _ => run.TextDecorations?.Any( decoration => decoration.Location == TextDecorationLocation.Strikethrough ) == true
    };

    private static bool InlineSpanHasFormat( DesignInlineSpan span, InlineFormat format ) => format switch
    {
        InlineFormat.Bold => span.Weight == FontWeight.Bold,
        InlineFormat.Italic => span.Slant == FontStyle.Italic,
        InlineFormat.Underline => span.Decorations?.Any( decoration => decoration.Location == TextDecorationLocation.Underline ) == true,
        InlineFormat.Superscript => span.Baseline == BaselineAlignment.Superscript,
        InlineFormat.Subscript => span.Baseline == BaselineAlignment.Subscript,
        _ => span.Decorations?.Any( decoration => decoration.Location == TextDecorationLocation.Strikethrough ) == true
    };
}
