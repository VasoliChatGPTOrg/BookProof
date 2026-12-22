using Vipl.BookProof.Typography;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Suggests a language for the selected text and lists the languages that the revision declares.</summary>
public sealed class SourceLanguageReview( ISourceDialogHost host )
{
    /// <summary>Marks the selected range with the detected language after the user confirms it.</summary>
    public Task DetectAsync() => host.ContentEdits.RunAsync( SourceLanguageCommands.Detect,
        async edit =>
    {
        var candidate = await edit.DescribeAsync( SourceLanguageDetection.Inspect );
        if ( !edit.IsCurrent )
            return;
        var canApply = edit.Profile.AllowedElements.Contains( HtmlTags.Span ) && SourceLanguage.AllowsAttributes( edit.Profile );
        if ( await host.ShowAsync<string?>( new LanguageDetectionDialog( candidate, canApply ) ) is not { } tag
            || !edit.CanApply( SourceEditingText.LanguageTargetChangedSelectTheCurrentTargetAndRetry ) )
            return;
        var result = await edit.Session.ApplyDetectedLanguageAsync( edit.Buffer, edit.Anchor, edit.Active, tag, edit.Cancellation );
        await edit.ShowAsync( result, SourceEditingText.DetectedLanguageApplied );
    } );

    /// <summary>Reads the declared languages of every revision document and opens the place the user chooses.</summary>
    public async Task ShowInventoryAsync( LatestOperation.Ticket work )
    {
        var session = host.Session;
        if ( host.CommandRefused( SourceLanguageCommands.Inventory ) || session.Project.After is not { } book )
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
