using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Publishing;

/// <summary>What a publication must have or pass before it is exported, in the order a publisher settles it.</summary>
public enum PublicationCheckKind
{
    Format, Drafts, Title, Language, Identifier, Creator, Cover, Contents, Validation
}

/// <summary>Whether a check is settled, deserves a look, or makes the export refuse.</summary>
public enum PublicationCheckLevel
{
    Ready, Attention, Blocking
}

/// <summary>What a check found; the application words it.</summary>
public enum PublicationFinding
{
    Present,
    Missing,
    NotAnEpub,
    NoDrafts,
    PendingDrafts,
    InvalidDrafts,
    ValidationCurrent,
    ValidationWarnings,
    ValidationErrors,
    ValidationBlocksExport,
    ValidationFailed,
    ValidationNotRun,
    ValidationStale,
    ValidationAwaitsDrafts
}

/// <summary>
/// One check with the value it found, such as the title, or the count it is about, such as the drafts or errors. Warnings
/// that stand beside errors have a count of their own.
/// </summary>
public sealed record PublicationCheck( PublicationCheckKind Kind, PublicationCheckLevel Level, PublicationFinding Finding, string? Value = null, int Count = 0, int Warnings = 0 );

/// <summary>
/// The publication dashboard of a revision (#465): its required metadata, cover and contents, its drafts and the state
/// of its validation, each as one check. A check is blocking exactly where the EPUB export refuses, so the dashboard
/// never promises an export the command would decline; everything else that a publisher should settle is attention.
/// Reading changes nothing and runs no validation.
/// </summary>
public sealed record PublicationReadiness( ImmutableArray<PublicationCheck> Checks )
{
    private const string TitleName = "title", LanguageName = "language", IdentifierName = "identifier", CreatorName = "creator";

    public bool CanExport => Blocking == 0;

    public int Blocking => Checks.Count( check => check.Level == PublicationCheckLevel.Blocking );

    public int Attention => Checks.Count( check => check.Level == PublicationCheckLevel.Attention );

    /// <summary>The check to settle first: one that blocks the export before one that only deserves a look. Minus one when all are ready.</summary>
    public int FirstUnsettled => Checks
        .Select( ( check, index ) => ( check.Level, Index: index ) )
        .Where( check => check.Level != PublicationCheckLevel.Ready )
        .OrderByDescending( check => check.Level )
        .Select( check => check.Index )
        .DefaultIfEmpty( - 1 )
        .First();

    public PublicationCheck this[ PublicationCheckKind kind ] => Checks.Single( check => check.Kind == kind );

    /// <summary>Reads the committed <paramref name="revision"/> with the validation state of its session.</summary>
    public static PublicationReadiness Read( Book? revision, ValidationState validation, ValidationProfile profile )
    {
        if ( revision is not { IsEpub: true } )
            return new( [ new( PublicationCheckKind.Format, PublicationCheckLevel.Blocking, PublicationFinding.NotAnEpub, revision?.Name ) ] );
        return new(
            [
                new( PublicationCheckKind.Format, PublicationCheckLevel.Ready, PublicationFinding.Present, revision.Name ),
                Drafts( validation ),
                Metadata( revision, PublicationCheckKind.Title, TitleName ),
                Metadata( revision, PublicationCheckKind.Language, LanguageName ),
                Metadata( revision, PublicationCheckKind.Identifier, IdentifierName ),
                Metadata( revision, PublicationCheckKind.Creator, CreatorName ),
                Found( PublicationCheckKind.Cover, BookCover.Read( revision ).Path ),
                BookContents.Listed( revision )
                ? new( PublicationCheckKind.Contents, PublicationCheckLevel.Ready, PublicationFinding.Present )
                : new( PublicationCheckKind.Contents, PublicationCheckLevel.Attention, PublicationFinding.Missing ),
                Validation( validation, profile )
        ] );
    }

    private static PublicationCheck Metadata( Book revision, PublicationCheckKind kind, string name ) => Found( kind,
        revision.Metadata.FirstOrDefault( item => item.Name == name && !string.IsNullOrWhiteSpace( item.Value ) )?.Value.Trim() );

    private static PublicationCheck Found( PublicationCheckKind kind, string? value ) => value is null
        ? new( kind, PublicationCheckLevel.Attention, PublicationFinding.Missing )
        : new( kind, PublicationCheckLevel.Ready, PublicationFinding.Present, value );

    private static PublicationCheck Drafts( ValidationState validation ) => validation switch
    {
        { InvalidDrafts: > 0 } => new( PublicationCheckKind.Drafts, PublicationCheckLevel.Blocking, PublicationFinding.InvalidDrafts, Count: validation.InvalidDrafts ),
        { PendingDrafts: > 0 } => new( PublicationCheckKind.Drafts, PublicationCheckLevel.Attention, PublicationFinding.PendingDrafts, Count: validation.PendingDrafts ),
        _ => new( PublicationCheckKind.Drafts, PublicationCheckLevel.Ready, PublicationFinding.NoDrafts )
    };

    /// <summary>
    /// Committed results block an export only while no draft is pending, because the export commits the drafts and the
    /// results then no longer describe what is written; pending drafts therefore leave the validation to be repeated.
    /// </summary>
    private static PublicationCheck Validation( ValidationState validation, ValidationProfile profile )
    {
        var check = validation.Check;

        if ( validation.PendingDrafts > 0 )
            return Result( PublicationCheckLevel.Attention, PublicationFinding.ValidationAwaitsDrafts, validation.PendingDrafts );
        if ( check.Failure is not null )
            return Result( PublicationCheckLevel.Blocking, PublicationFinding.ValidationFailed );
        if ( check.BlocksExport( profile ) )
            return Result( PublicationCheckLevel.Blocking, PublicationFinding.ValidationBlocksExport, check.Counts.Errors, check.Counts.Warnings );
        if ( check.Version == ValidationCheck.UnvalidatedVersion )
            return Result( PublicationCheckLevel.Attention, PublicationFinding.ValidationNotRun );
        if ( validation.IsStale )
            return Result( PublicationCheckLevel.Attention, PublicationFinding.ValidationStale );
        if ( check.Counts.Errors > 0 )
            return Result( PublicationCheckLevel.Attention, PublicationFinding.ValidationErrors, check.Counts.Errors, check.Counts.Warnings );
        return check.Counts.Warnings > 0
            ? Result( PublicationCheckLevel.Attention, PublicationFinding.ValidationWarnings, check.Counts.Warnings )
            : Result( PublicationCheckLevel.Ready, PublicationFinding.ValidationCurrent );

        PublicationCheck Result( PublicationCheckLevel level, PublicationFinding finding, int count = 0, int warnings = 0 ) =>
            new( PublicationCheckKind.Validation, level, finding, check.Failure, count, warnings );
    }
}
