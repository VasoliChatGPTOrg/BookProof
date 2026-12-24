using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// Applies the profile's input encoding to the output copy (#690, transferred from #451: "encoding at import with valid
/// declared/auto and override handling, never reinterpret existing Unicode silently"). With an override, a document that does not
/// decode as it declares, or that declares a legacy single-byte encoding, is read in the chosen encoding instead and printed as
/// UTF-8. A document that already decodes as Unicode keeps its text, and a refusal says the override was not applied to it.
/// </summary>
public static class PrintInputEncoding
{
    /// <summary>The profile setting read here.</summary>
    public const string SettingKey = "encoding";

    /// <summary>The setting's value that reads each document as it declares itself.</summary>
    private const string Declared = "declared-automatic";

    /// <summary>The output copy with the override applied, how many documents it read anew and the documents it kept.</summary>
    internal static ( BookSnapshot Book, int Changed, ImmutableArray<string> Refusals ) Apply( BookSnapshot book, PrintProfile profile, CancellationToken ct )
    {
        var chosen = PrintProfiles.Value( profile, SettingKey ).Text;
        if ( chosen.Length == 0 || chosen == Declared )
            return ( book, 0, [] );

        var refusals = ImmutableArray.CreateBuilder<string>();
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var encoding = Encoding.GetEncoding( chosen, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback );
        var written = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var path in book.ReadingOrder.Distinct( StringComparer.Ordinal ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( !book.TryGetResource( path, out var bytes ) )
                continue;
            if ( Unicode( bytes ) is { } stated )
            {
                if ( stated.CodePage != encoding.CodePage )
                {
                    refusals.Add( ErrorText.Format( PrintText.PrintEncodingKeptUnicode, path, chosen ) );
                }

                continue;
            }

            try
            {
                written[ path ] = encoding.GetString( bytes.AsSpan() );
            }
            catch ( DecoderFallbackException )
            {
                refusals.Add( ErrorText.Format( PrintText.PrintEncodingNotDecodable, path, chosen ) );
            }
        }

        return ( book.WithDocuments( written ), written.Count, refusals.ToImmutable() );
    }

    // The encoding of a document that decodes as Unicode as it declares itself, or null for a legacy or undecodable one.
    private static Encoding? Unicode( ImmutableArray<byte> bytes )
    {
        try
        {
            var name = Book.SourceEncodingName( bytes );
            Book.Decode( bytes );
            return Encoding.GetEncoding( name ) is { CodePage: 65001 or 1200 or 1201 or 12000 or 12001 } stated ? stated : null;
        }
        catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException or ArgumentException )
        {
            return null;
        }
    }
}
