using PeachDrawing.PDF;
using PeachImage;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// What the cover and metadata settings of a profile bring to one print (#457, #593): the replacement cover image read for
/// it, the findings about the cover and the output metadata, and the document information and XMP metadata of its PDF.
/// </summary>
internal static class PrintMatterOutput
{
    /// <summary>
    /// Reads the replacement cover image where the cover mode prints one, or reports why it cannot be read; a mode that
    /// prints no cover reads no file. The book's own cover is printed where the image cannot be read.
    /// </summary>
    internal static PrintReplacementCover? LoadCover( PrintFrontMatter matter, ImmutableArray<PrintFinding>.Builder findings )
    {
        if ( matter.CoverMode != PrintCoverMode.Source )
            return null;
        if ( matter.EmbeddedCover is { } embedded )
            return ReadEmbeddedCover( embedded, findings );
        if ( matter.CoverFile.Length == 0 )
            return null;
        var cover = PrintReplacementCover.Load( matter.CoverFile, out var problem );
        if ( problem is { } reason )
        {
            findings.Add( new( PrintFindingKind.ReplacementCoverNotReadable, PrintReplacementCover.Message( reason, matter.CoverFile ) ) );
        }

        return cover;
    }

    /// <summary>Checks that the renderer can read the embedded image header before replacing the book's cover.</summary>
    private static PrintReplacementCover? ReadEmbeddedCover( PrintProfileCoverAsset asset, ImmutableArray<PrintFinding>.Builder findings )
    {
        try
        {
            using var stream = new MemoryStream( [ .. asset.Bytes ], writable: false );
            if ( Image.Identify( stream ) is { Width: > 0, Height: > 0 } )
                return new( asset.Name, asset.MediaType, asset.Bytes );
        }
        catch ( Exception error ) when ( error is ImageFormatException or InvalidDataException or IOException or NotSupportedException or InvalidOperationException or ArgumentException )
        {
            // The print flow will keep the original cover for this asset.
        }

        findings.Add( new( PrintFindingKind.ReplacementCoverNotReadable, PrintReplacementCover.Message( PrintCoverFileProblem.Unreadable, asset.Name ) ) );
        return null;
    }

    /// <summary>What the output metadata states that the PDF cannot carry: a language, date or rating it cannot read, and fields it has no place for.</summary>
    internal static IEnumerable<PrintFinding> MetadataFindings( PrintOutputMetadata metadata, PrintPdfSettings settings )
    {
        if ( metadata.LanguageNotValid )
        {
            yield return new( PrintFindingKind.OutputLanguageNotValid, PrintText.PrintOutputLanguageNotValid );
        }

        if ( metadata.PublicationDateNotValid )
        {
            yield return new( PrintFindingKind.OutputMetadataNotValid, ErrorText.Format( PrintModelText.PrintPublicationDateNotValid, metadata.PublicationDate ) );
        }

        if ( metadata.RatingNotValid )
        {
            yield return new( PrintFindingKind.OutputMetadataNotValid, ErrorText.Format( PrintModelText.PrintRatingNotValid, metadata.Rating, PrintOutputMetadata.MaximumRating ) );
        }

        var pdf = PrintPdfMetadata.Map( metadata, settings.IsPdfA );
        if ( !pdf.NotWrittenUndated.IsEmpty )
        {
            yield return new( PrintFindingKind.OutputMetadataNotWritten, ErrorText.Format( PrintText.PrintMetadataNeedsPublicationDate, string.Join( ", ", pdf.NotWrittenUndated ) ) );
        }

        if ( !pdf.NotWrittenInPdfA.IsEmpty )
        {
            yield return new( PrintFindingKind.OutputMetadataNotWritten, ErrorText.Format( PrintText.PrintMetadataNotInPdfA, string.Join( ", ", pdf.NotWrittenInPdfA ) ) );
        }
    }

    /// <summary>States the creation date and the XMP metadata of the output in the options of its PDF; the same output always gives the same values.</summary>
    internal static void Describe( PdfComposerOptions options, PrintOutputMetadata metadata, PrintPdfSettings settings )
    {
        var pdf = PrintPdfMetadata.Map( metadata, settings.IsPdfA );
        options.CreationDate = CreationDate( pdf, settings );
        if ( pdf.Xmp is { } xmp )
        {
            options.CustomXmpProperties.Add( xmp );
        }
    }

    /// <summary>The creation date the PDF of an output states, which its imposed sheets state too (#688); null where it states none.</summary>
    internal static DateTimeOffset? CreationDate( PrintOutputMetadata metadata, PrintPdfSettings settings ) => CreationDate( PrintPdfMetadata.Map( metadata, settings.IsPdfA ), settings );

    // PDF/UA must state a creation date too (#596); an undated output takes the same fixed date as PDF/A.
    private static DateTimeOffset? CreationDate( PrintPdfMetadata pdf, PrintPdfSettings settings ) =>
        pdf.CreationDate ?? ( settings.Format == PrintPdfFormat.PdfUa1 ? PrintPdfMetadata.UndatedCreation : null );
}
