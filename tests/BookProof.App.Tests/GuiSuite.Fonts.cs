using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Platform;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private static XElement WordSpan( string source, string word ) => XDocument.Parse( source ).Descendants()
        .Single( element => element.Name.LocalName == HtmlTags.Span && element.Value == word );

    private void FontCatalogChecks()
    {
        // Issue #211: the font choice lists the book's, the generic and the installed families, and Design renders the first
        // family it can use. Issue #500 (TD-53): every rendered family is looked up in the design blocks as the view shows them
        // at that moment, which the lookup now states instead of enumerating one captured query again for each paragraph.
        // Issue #688 (EPUB 3.3, section 4.4): a font the book ships obfuscated renders in its own face as well, as it prints.
        // Its key is the SHA-1 of the sample's identifier, urn:bookproof:sample, as sha1sum gives it.
        Test( "The ribbon font choice offers the book's, the generic and every installed family, shows the selected paragraph's family, lists an unavailable one as not installed, and Design renders embedded and installed families",
            () =>
        {
            var installed = FontManager.Current.SystemFonts
                .Select( family => family.Name )
                .FirstOrDefault( name => name.Length > 0 && !CssFontFamilies.IsGeneric( name ) && !name.Contains( '\'' ) );
            var book = Sample( "revision.epub" );
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Fonts</title><style>@font-face { font-family: 'Proof Face'; src: url(proof.woff2) } @font-face { font-family: 'Embedded Face'; src: url(fonts/embedded.ttf) } @font-face { font-family: 'Obfuscated Face'; src: url(fonts/obfuscated.ttf) } #a { font-family: 'Proof Face', serif } #b { font-family: 'No Such Family', monospace } #c { font-family: '"
                + ( installed ?? CssFontFamilies.Serif ) + "', serif } #e { font-family: 'Embedded Face', serif } #o { font-family: 'Obfuscated Face', serif }</style></head><body><p id='a'>Alpha</p><p id='b'>Beta</p><p id='c'>Gamma</p><p id='e'>Embedded</p><p id='o'>Obfuscated</p></body></html>";
            using ( var asset = AssetLoader.Open( new Uri( "avares://BookProof.UI/Assets/Fonts/DejaVuSansMono.ttf" ) ) )
            {
                using var bytes = new MemoryStream();
                asset.CopyTo( bytes );
                book.Resources[ "fonts/embedded.ttf" ] = [ .. bytes.ToArray() ];
                var key = Convert.FromHexString( "cafa0d697f41a1ac114569e04cdd5c8ca5c11c63" );
                book.Resources[ "fonts/obfuscated.ttf" ] = [ .. bytes.ToArray().Select( ( value, index ) => index < 1040 ? ( byte ) ( value ^ key[ index % key.Length ] ) : value ) ];
                book.Resources[ "META-INF/encryption.xml" ] = [ .. """
                    <encryption xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><EncryptedData xmlns="http://www.w3.org/2001/04/xmlenc#">
                    <EncryptionMethod Algorithm="http://www.idpf.org/2008/embedding"/><CipherData><CipherReference URI="fonts/obfuscated.ttf"/></CipherData>
                    </EncryptedData></encryption>
                    """u8 ];
            }
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
            var baseline = Snapshot( book );
            var studio = OpenRevision( book );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var fonts = Find<ComboBox>( studio, "StudioFontFamily" );
            studio.SelectParagraph( buffer, 0 );
            Dispatcher.UIThread.RunJobs();
            var choices = fonts.Items.OfType<FontChoice>().ToArray();
            Check( choices.Contains( new FontChoice( "Proof Face", FontSource.Book ) ) && CssFontFamilies.Generic.All( family => choices.Contains( new FontChoice( family, FontSource.Generic ) ) )
                && FontCatalog.Installed.All( family => choices.Any( choice => string.Equals( choice.Family, family, StringComparison.OrdinalIgnoreCase ) ) ),
                "The font choice did not offer the book, generic and installed families" );
            Check( fonts.SelectedItem is FontChoice { Family: "Proof Face", Source: FontSource.Book }, "The selected paragraph's book font was not shown: " + fonts.SelectedItem );

            studio.SelectParagraph( buffer, 1 );
            Dispatcher.UIThread.RunJobs();
            Check( fonts.SelectedItem is FontChoice { Family: "No Such Family", Source: FontSource.Missing } && fonts.Items[ 0 ] is FontChoice { Source: FontSource.Missing },
                "An unavailable authored family was not listed as not installed: " + fonts.SelectedItem );
            Check( Preserved( book, baseline ) && !buffer.Modified, "Showing the selection's font changed the book" );

            Execute( studio, "view-design" );
            var views = studio.Views[ BookSide.Revision ];
            Check( Rendered( "a" ) == StudioControls.Serif && Rendered( "b" ) == StudioControls.Mono,
                "A family missing on this system did not fall back to the next family in its list" );
            Check( installed is null || Rendered( "c" ).Name == installed, "An installed family was not used to render its paragraph: " + Rendered( "c" ).Name );
            foreach ( var ( id, name ) in new[] { ( "e", "Embedded Face" ), ( "o", "Obfuscated Face" ) } )
            {
                var embedded = Rendered( id );
                Check( embedded.Name == name && FontManager.Current.TryGetGlyphTypeface( new Typeface( embedded ), out var face ) && face.FamilyName == "DejaVu Sans Mono",
                    "The family the book embeds was not rendered with its own face: " + embedded );
            }
            return;

            FontFamily Rendered( string id ) =>
                EditableDesignParagraph.DisplayOf( views.DesignBlocks.Single( item => item.Value.Tag is DocumentLocation location && location.ElementId == id ).Value )!.FontFamily;
        } );
    }

    /// <summary>
    /// Focuses the inline paragraph in Design and selects its text between two offsets. A step of the character font check
    /// (#675 test duplication), which states its own provenance.
    /// </summary>
    private static void SelectInlineText( StudioWindow studio, int start, int end )
    {
        var paragraph = InlineParagraph( studio );
        paragraph.Display.Focus();
        paragraph.Display.SelectionStart = start;
        paragraph.Display.SelectionEnd = end;
    }

    private void CharacterFontChecks()
    {
        Test( "Picking a font family and a size in the ribbon gives the Design selection managed classes, renders them inline, shows them as the selection's font and undoes each in one step",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = Sample( "revision.epub" );
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Fonts</title></head><body><p id='p'>Zero <em>marked</em> tail</p></body></html>";
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-design" );
            var fonts = Find<ComboBox>( studio, "StudioFontFamily" );
            var sizes = Find<ComboBox>( studio, "StudioFontSize" );
            SelectInlineText( studio, "Zero ".Length, "Zero ".Length );
            fonts.SelectedItem = new FontChoice( CssFontFamilies.Serif, FontSource.Generic );
            PumpCommand( studio );
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && new[]
            {
                FormattingText.SelectTextForInlineFormatting, UiText.SelectARevisionParagraphInDesignOrCodeFirst
            }.Contains( studio.GlobalStatus.Text ?? "" ),
                "A font pick without selected text changed the book or gave no reason: " + studio.GlobalStatus.Text );

            SelectInlineText( studio, "Zero ".Length, "Zero marked".Length );
            fonts.SelectedItem = new FontChoice( CssFontFamilies.Monospace, FontSource.Generic );
            PumpCommand( studio );
            Dispatcher.UIThread.RunJobs();
            var after = studio.Session.Project.After!;
            var written = after.GetDocumentSource( "book.xhtml" );
            var fontSpan = WordSpan( written, "marked" );
            var fontClasses = fontSpan.Attribute( "class" )!.Value;
            Check( fontSpan.Parent?.Name.LocalName == "em" && fontClasses.Split( ' ' ).All( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) )
                && after.StylesheetPaths.Any( path => Book.Decode( after.Resources[ path ] ).Contains( "font-family: monospace;", StringComparison.Ordinal ) ),
                "The font family was not applied as a managed class: " + written );
            var marked = InlineParagraph( studio ).Display.Inlines!.OfType<Run>().Single( run => run.Text == "marked" );
            Check( marked.FontFamily == StudioControls.Mono, "Design did not render the selected text in its new family" );
            Check( fonts.SelectedItem is FontChoice { Family: CssFontFamilies.Monospace },
                $"The font choice did not show the selected text's family: {fonts.SelectedItem}; paragraph={studio.StyleSelection}; revision={studio.Session.Open( BookSide.Revision, "book.xhtml" ).Revision}; range={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection}" );

            sizes.SelectedItem = "24px";
            PumpCommand( studio );
            Dispatcher.UIThread.RunJobs();
            written = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var display = InlineParagraph( studio ).Display;
            marked = display.Inlines!.OfType<Run>().Single( run => run.Text == "marked" );
            var sizedClasses = WordSpan( written, "marked" ).Attribute( "class" )!.Value.Split( ' ' );
            Check( fontClasses.Split( ' ' ).All( sizedClasses.Contains ) && sizedClasses.Length > fontClasses.Split( ' ' ).Length, "The size did not join the covered span's classes: " + written );
            Check( Math.Abs( marked.FontSize - display.FontSize * 24 / 16 ) < .01 && Equals( sizes.SelectedItem, "24px" ),
                $"The size was not rendered or shown: {marked.FontSize} in {display.FontSize}" );

            Execute( studio, "undo" );
            written = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            Check( WordSpan( written, "marked" ).Attribute( "class" )?.Value == fontClasses, "Undo did not remove only the size" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source, "Undo did not restore the document" );
        } );
    }
}
