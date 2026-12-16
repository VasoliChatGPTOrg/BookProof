using System.Globalization;
using System.Xml;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.BlockEditing.Tests;

internal sealed partial class BlockEditingSuite
{
    private async Task TagEditing()
    {
        // Introduced by 09ab2960 "Implement safe undoable XHTML source formatting" (no issue cited): source formatting
        // preserves mixed text, opaque XML sections and selection offsets.
        await Test( "Source structural commands preserve ranges identities Unicode and reject unsafe boundaries",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Structure</title></head><body><p id='p'>Čć word <em id='mark' title='1 > 0'>nested</em> tail.</p><p>Second</p><c:box>foreign</c:box></body></html>";
                var start = OffsetOf( source, "word" );
                var end = OffsetOf( source, " tail" );
                var wrapped = SourceTags.Wrap( source, end, start, "strong" );
                Check( wrapped.Text.Contains( "<strong>word <em id='mark' title='1 > 0'>nested</em></strong>" ) );
                Check( wrapped.Anchor > wrapped.Active && wrapped.Text[ wrapped.Active .. wrapped.Anchor ] == source[ start .. end ] );
                var unwrapped = SourceTags.Unwrap( wrapped.Text, wrapped.Anchor, wrapped.Active );
                Check( unwrapped.Text == source && unwrapped.Anchor == end && unwrapped.Active == start );
                var nested = OffsetOf( source, "nested" );
                var renamed = SourceTags.Rename( source, nested, nested + 6, "strong" );
                Check( renamed.Text.Contains( "<strong id='mark' title='1 > 0'>nested</strong>" ) && renamed.Text[ renamed.Anchor .. renamed.Active ] == "nested" );
                var paragraph = SourceTags.Rename( source, start, start + 4, "h2" );
                Check( paragraph.Text.Contains( "<h2 id='p'>" ) && paragraph.Text.Contains( "</h2><p>Second" ) );
                RefusesEdit( () => SourceTags.Unwrap( source, nested, nested ) );
                RefusesEdit( () => SourceTags.Rename( source, start, start, "span" ) );
                RefusesEdit( () => SourceTags.Wrap( source, source.IndexOf( "<p id=", StringComparison.Ordinal ), source.IndexOf( "<c:box>", StringComparison.Ordinal ), "span" ) );
                RefusesEdit( () => SourceTags.Wrap( source, source.IndexOf( "id='p'", StringComparison.Ordinal ) + 4, start, "em" ) );
                RefusesEdit( () => SourceTags.Rename( source, source.IndexOf( "foreign", StringComparison.Ordinal ), source.IndexOf( "foreign", StringComparison.Ordinal ), "span" ) );
                var title = source.IndexOf( "Structure", StringComparison.Ordinal );
                RefusesEdit( () => SourceTags.Wrap( source, title, title + 9, "em" ) );
                const string restricted = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><style>text</style><ul> </ul></body></html>";
                var raw = restricted.IndexOf( "text", StringComparison.Ordinal );
                RefusesEdit( () => SourceTags.Wrap( restricted, raw, raw + 4, "span" ) );
                var space = restricted.IndexOf( "<ul>", StringComparison.Ordinal ) + 4;
                RefusesEdit( () => SourceTags.Wrap( restricted, space, space + 1, "span" ) );
                var unicode = source.Replace( "Čć", "😀" );
                var split = unicode.IndexOf( "😀", StringComparison.Ordinal ) + 1;
                RefusesEdit( () => SourceTags.Wrap( unicode, split, split + 1, "em" ) );
                const string prefixed = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'>\r<h:head/><h:body><h:em>word</h:em></h:body></h:html>";
                var caret = prefixed.IndexOf( "word", StringComparison.Ordinal );
                Check( SourceTags.Rename( prefixed, caret, caret, "strong" ).Text.Contains( "<h:strong>word</h:strong>" ) );
                return Task.CompletedTask;

                void RefusesEdit( Action action )
                {
                    try
                    {
                        action();
                        throw new CheckFailedException( "Unsafe structural command accepted" );
                    }
                    catch ( InvalidDataException )
                    {
                    }
                    catch ( XmlException )
                    {
                    }
                }
            } );
        // 7230f37a and #678. Preserve the public tag policy mutation check from CoreSuite.MarkupAndErrors.
        await Test( "The tag picker cannot mutate the allowed wrappers",
            () =>
            {
                try
                {
                    ( ( IList<string> ) SourceTags.InlineTags )[ 0 ] = "script";
                    throw new CheckFailedException( "Shared element policies accepted mutation." );
                }
                catch ( NotSupportedException )
                {
                }
                return Task.CompletedTask;
            } );
        // 7230f37a and #678. Keep the localized refusal check from CoreSuite.MarkupAndErrors with the tag command.
        await Test( "An unsupported wrapper reports the localized structural error",
            () =>
            {
                var previous = CultureInfo.CurrentUICulture;
                try
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
                    const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Text</p></body></html>";
                    try
                    {
                        SourceTags.Wrap( source, 0, 0, "script" );
                        throw new CheckFailedException( "Unsupported structural tag was accepted." );
                    }
                    catch ( InvalidDataException error )
                    {
                        Check( error.Message == ErrorText.ChooseASupportedInlineWrapper );
                        Check( error.Message != ErrorText.Resources.GetString( nameof( ErrorText.ChooseASupportedInlineWrapper ), CultureInfo.InvariantCulture ) );
                    }
                }
                finally
                {
                    CultureInfo.CurrentUICulture = previous;
                }
                return Task.CompletedTask;
            } );
    }
}
