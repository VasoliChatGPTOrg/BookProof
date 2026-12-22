using Vipl.BookProof.Typography;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Suggests a language for the selected text and lists the languages that the revision declares.</summary>
public sealed class SourceLanguageReview( ISourceDialogHost host )
{
    public const string Inventory = "book-languages";

    /// <summary>Marks the selected range with the detected language after the user confirms it.</summary>
    public Task DetectAsync() => host.ContentEdits.RunDialogAsync( SourceLanguageCommands.Detect,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var candidate = await SourceContentEdits.DescribeAsync( input, work, SourceLanguageDetection.Inspect );
        if ( !Current() )
            return;
        var canApply = context.Profile.AllowedElements.Contains( HtmlTags.Span ) && SourceLanguage.AllowsAttributes( context.Profile );
        if ( await host.ShowAsync<string?>( new LanguageDetectionDialog( candidate, canApply ) ) is not { } tag )
            return;
        if ( !Current() )
        {
            host.ShowStatus( SourceEditingText.LanguageTargetChangedSelectTheCurrentTargetAndRetry );
            return;
        }
        var range = input.Range;
        var result = await input.Source.Session.ApplyDetectedLanguageAsync( input.Source.Buffer, range.Anchor, range.Active, tag, work.Token );
        await host.ContentEdits.ShowTransactionAsync( input, result, SourceEditingText.DetectedLanguageApplied );
        return;

        bool Current() => work.IsCurrent && host.ContentEdits.IsCurrent( context );
    } );

    /// <summary>Reads the declared languages of every revision document and opens the place the user chooses.</summary>
    public async Task ShowInventoryAsync( LatestOperation.Ticket work )
    {
        var session = host.Session;
        if ( host.CommandRefused( Inventory ) || session.Project.After is not { } book )
            return;
        var version = session.ChangeVersion;
        var sources = host.Selections.ReadRevision( book );
        var metadata = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
        var excluded = session.Buffers.Count( buffer => buffer is { Side: BookSide.Revision, Error: not null } );
        var uses = await Task.Run( () => sources.SelectMany( source => ContentLanguages.Read( source.Path, source.Text, work.Token ) ).ToArray(), work.Token );
        if ( !Current() || await host.ShowAsync<ContentLanguageUse?>( new LanguageInventoryDialog( uses, metadata, excluded ) ) is not { } use )
            return;
        if ( !Current() )
        {
            host.ShowStatus( SourceEditingText.LanguageInventoryChanged );
            return;
        }
        await host.OpenAsync( new( BookSide.Revision, use.Path )
        {
            SourceOffset = use.Offset
        } );
        return;

        bool Current() => work.IsCurrent && !host.Closed && ReferenceEquals( host.Session, session ) && ReferenceEquals( session.Project.After, book ) && session.ChangeVersion == version;
    }
}
