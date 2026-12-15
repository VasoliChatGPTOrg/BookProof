namespace Vipl.BookProof.PrintModel;

/// <summary>The severity of an inspection result. An unreadable output or a contradicted claim blocks export.</summary>
public enum PrintPdfCheckSeverity
{
    Note, Warning, Contradiction, Unreadable
}

/// <summary>One statement of the preflight about a written PDF (#596), in the words of the interface.</summary>
public sealed record PrintPdfCheck( PrintPdfCheckSeverity Severity, string Message );

/// <summary>What a written PDF should be: the size of its pages or sheets and the bleed the profile states, in micrometres.</summary>
public readonly record struct PrintPdfExpectation( long WidthMicrometers, long HeightMicrometers, long BleedMicrometers );

/// <summary>
/// The preflight of a written PDF (#596): what <see cref="PrintPdfInspection"/> read back from the file, compared with what
/// the settings asked for. It states the actual page boxes against the size and bleed the profile states, the fonts and
/// whether each is embedded, images that print below the resolution the profile states, the tagged structure, and the
/// conformance the file claims, with the structural requirements of that claim it can check. A claim the file itself
/// contradicts is a <see cref="PrintPdfCheckSeverity.Contradiction"/>: the file must not be written with it. No check here
/// is an independent validation, and every claim says so.
/// </summary>
public static class PrintPdfPreflight
{
    private const double MillimetresPerPoint = 25.4 / PrintPdfImage.PointsPerInch;

    private const double MicrometersPerPoint = MillimetresPerPoint * 1000;

    /// <summary>The difference between a box and the size it should be that is still the same size: the rounding of points.</summary>
    private const double SizeToleranceMicrometers = 100;

    /// <summary>A pixel more or less is the rounding of a resampled image, not too low a resolution.</summary>
    private const int ResampledPixelTolerance = 1;

    private const int UniversalAccessibilityPart = 1;

    public static ImmutableArray<PrintPdfCheck> Read( PrintPdfInspection inspection, PrintPdfSettings settings, PrintPdfExpectation expected )
    {
        ArgumentNullException.ThrowIfNull( inspection );
        ArgumentNullException.ThrowIfNull( settings );
        return [ .. Boxes( inspection, expected ), .. Fonts( inspection, settings ), .. Images( inspection, settings ), .. Structure( inspection, settings ), .. Conformance( inspection, settings ) ];
    }

    private static IEnumerable<PrintPdfCheck> Boxes( PrintPdfInspection inspection, PrintPdfExpectation expected )
    {
        foreach ( var group in inspection.Pages.GroupBy( page => ( Media: Size( page.Media ), Trim: Size( page.Trim ), Bleed: Size( page.Bleed ) ) ) )
        {
            yield return Note( ErrorText.Format( PrintModelText.PrintPdfPageBoxes, group.Count(), group.Key.Media, group.Key.Trim, group.Key.Bleed ) );
        }

        var different = inspection.Pages.FirstOrDefault( page => Math.Abs( page.Media.Width * MicrometersPerPoint - expected.WidthMicrometers ) > SizeToleranceMicrometers
                                                                 || Math.Abs( page.Media.Height * MicrometersPerPoint - expected.HeightMicrometers ) > SizeToleranceMicrometers );
        if ( different is not null )
        {
            yield return Warning( ErrorText.Format( PrintModelText.PrintPdfPageSizeDiffers, different.Index + 1, Size( different.Media ),
                Millimetres( expected.WidthMicrometers / MicrometersPerPoint ), Millimetres( expected.HeightMicrometers / MicrometersPerPoint ) ) );
        }

        if ( expected.BleedMicrometers > 0 && inspection.Pages.All( page => page.Bleed is null ) )
        {
            yield return Note( ErrorText.Format( PrintModelText.PrintPdfNoBleedBox, Millimetres( expected.BleedMicrometers / MicrometersPerPoint ) ) );
        }
    }

    private static IEnumerable<PrintPdfCheck> Fonts( PrintPdfInspection inspection, PrintPdfSettings settings )
    {
        if ( inspection.Fonts.IsEmpty )
        {
            yield break;
        }
        yield return Note( ErrorText.Format( PrintModelText.PrintPdfFonts,
            inspection.Fonts.Length,
            inspection.Fonts.Count( font => font.Embedded ),
            inspection.Fonts.Count( font => font.Subset ),
            string.Join( ", ", inspection.Fonts.Select( font => font.Name ) ) ) );
        var claims = settings.Format != PrintPdfFormat.Pdf;
        foreach ( var font in inspection.Fonts.Where( font => !font.Embedded ) )
        {
            yield return new( claims ? PrintPdfCheckSeverity.Contradiction : PrintPdfCheckSeverity.Warning, ErrorText.Format( PrintModelText.PrintPdfFontNotEmbedded, font.Name ) );
        }
    }

    private static IEnumerable<PrintPdfCheck> Images( PrintPdfInspection inspection, PrintPdfSettings settings )
    {
        if ( inspection.Images.IsEmpty )
        {
            yield break;
        }
        yield return Note( ErrorText.Format( PrintModelText.PrintPdfImages,
            inspection.Images.Length,
            Math.Round( inspection.Images.Min( image => image.Resolution ) ),
            settings.ImageResolution > 0 ? settings.ImageResolution : PrintModelText.PrintPdfImagesKeptAsTheyAre ) );
        if ( settings.ImageResolution <= 0 )
        {
            yield break;
        }
        var target = settings.ImageResolution;
        var low = inspection.Images
            .Where( image => image.PixelWidth + ResampledPixelTolerance < target * image.WidthPoints / PrintPdfImage.PointsPerInch
                             || image.PixelHeight + ResampledPixelTolerance < target * image.HeightPoints / PrintPdfImage.PointsPerInch )
            .GroupBy( image => image.Object )
            .Select( placements => placements.MinBy( image => image.Resolution )! );
        foreach ( var image in low )
        {
            yield return Warning( ErrorText.Format( PrintModelText.PrintPdfImageBelowResolution,
                image.PageIndex + 1,
                Math.Round( image.Resolution ),
                image.PixelWidth,
                image.PixelHeight,
                Millimetres( image.WidthPoints ),
                Millimetres( image.HeightPoints ),
                target ) );
        }
    }

    private static IEnumerable<PrintPdfCheck> Structure( PrintPdfInspection inspection, PrintPdfSettings settings )
    {
        var structure = inspection.Structure;
        if ( !structure.HasStructureTree )
        {
            if ( settings.Tagged )
            {
                yield return Warning( PrintModelText.PrintPdfNotTagged );
            }

            yield break;
        }

        yield return Note( ErrorText.Format( PrintModelText.PrintPdfTagged,
            structure.ElementCount,
            string.Join( ", ",
                structure.Elements
                    .OrderByDescending( type => type.Value )
                    .ThenBy( type => type.Key, StringComparer.Ordinal )
                    .Select( type => $"{type.Key} {type.Value}" ) ) ) );
        ( int Count, string Message )[] gaps =
        [
            ( structure.FiguresWithoutAlternativeText, PrintModelText.PrintPdfFiguresWithoutAlternativeText ),
            ( structure.TablesWithoutHeaders, PrintModelText.PrintPdfTablesWithoutHeaders ),
            ( structure.SkippedHeadingLevels, PrintModelText.PrintPdfHeadingsSkipLevels )
        ];
        foreach ( var ( count, message ) in gaps.Where( gap => gap.Count > 0 ) )
        {
            yield return Warning( ErrorText.Format( message, count ) );
        }
    }

    private static IEnumerable<PrintPdfCheck> Conformance( PrintPdfInspection inspection, PrintPdfSettings settings )
    {
        var claims = inspection.Claims;
        var structure = inspection.Structure;
        var statedPdfA = settings.Format switch
        {
            PrintPdfFormat.PdfA2B => "2B",
            PrintPdfFormat.PdfA2U => "2U",
            _ => null
        };
        // A file that claims less than the profile states only falls short of it (the imposed sheets claim nothing); a claim
        // the profile does not state is one nobody asked this file to make.
        if ( claims.PdfA != statedPdfA )
        {
            yield return new( claims.PdfA is null ? PrintPdfCheckSeverity.Warning : PrintPdfCheckSeverity.Contradiction,
                ErrorText.Format( PrintModelText.PrintPdfClaimDiffers, Level( "PDF/A-", statedPdfA ), Level( "PDF/A-", claims.PdfA ) ) );
        }

        if ( claims.PdfA is not null )
        {
            string?[] missing =
            [
                claims.HasXmpMetadata ? null : PrintModelText.PrintPdfMissingXmp,
                claims.HasOutputIntent ? null : PrintModelText.PrintPdfMissingOutputIntent,
                inspection.Fonts.All( font => font.Embedded ) ? null : PrintModelText.PrintPdfMissingEmbeddedFonts
            ];
            foreach ( var requirement in missing.OfType<string>() )
            {
                yield return Contradiction( ErrorText.Format( PrintModelText.PrintPdfClaimContradicted, "PDF/A-" + claims.PdfA, requirement ) );
            }
        }

        var statesAccessible = settings.Format == PrintPdfFormat.PdfUa1;
        switch ( statesAccessible )
        {
            case true when claims.PdfUa != UniversalAccessibilityPart:
                yield return Warning( PrintModelText.PrintPdfAccessibleNotClaimed );
                break;
            case false when claims.PdfUa is { } part:
                yield return Contradiction( ErrorText.Format( PrintModelText.PrintPdfClaimDiffers, Level( "PDF/UA-", null ), "PDF/UA-" + part ) );
                break;
        }

        if ( claims.PdfUa is { } accessible )
        {
            string?[] missing =
            [
                structure.HasStructureTree ? null : PrintModelText.PrintPdfMissingStructureTree,
                structure.Marked ? null : PrintModelText.PrintPdfMissingMarked,
                structure.Language.Length > 0 ? null : PrintModelText.PrintPdfMissingLanguage,
                structure.DisplaysTitle ? null : PrintModelText.PrintPdfMissingDisplayedTitle
            ];
            foreach ( var requirement in missing.OfType<string>() )
            {
                yield return Contradiction( ErrorText.Format( PrintModelText.PrintPdfClaimContradicted, "PDF/UA-" + accessible, requirement ) );
            }
        }

        string?[] claimed = [ claims.PdfA is null ? null : "PDF/A-" + claims.PdfA, claims.PdfUa is null ? null : "PDF/UA-" + claims.PdfUa ];
        if ( claimed.Any( claim => claim is not null ) )
        {
            yield return Note( ErrorText.Format( PrintModelText.PrintPdfClaimNotValidated, string.Join( ", ", claimed.OfType<string>() ) ) );
        }
    }

    private static string Level( string prefix, string? level ) => level is null ? PrintModelText.PrintPdfNoClaim : prefix + level;

    private static string Size( PrintPdfBox? box ) => box is { } stated ? ErrorText.Format( PrintModelText.PrintPdfBoxSize, Millimetres( stated.Width ), Millimetres( stated.Height ) ) : PrintModelText.PrintPdfNoBox;

    private static double Millimetres( double points ) => Math.Round( points * MillimetresPerPoint, 1, MidpointRounding.AwayFromZero );

    private static PrintPdfCheck Note( string message ) => new( PrintPdfCheckSeverity.Note, message );

    private static PrintPdfCheck Warning( string message ) => new( PrintPdfCheckSeverity.Warning, message );

    private static PrintPdfCheck Contradiction( string message ) => new( PrintPdfCheckSeverity.Contradiction, message );
}
