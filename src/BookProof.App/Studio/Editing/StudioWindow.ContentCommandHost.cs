namespace Vipl.BookProof.App;

public sealed partial class StudioWindow : IAnchoredContentCommandHost
{
    /// <summary>What a content command shows beside the text, one view at a time (#440).</summary>
    internal AnchoredView BesideText => field ??= new( this, ReportEventFailure );

    /// <summary>In the Reading workspace a click on a word belongs to the command that answers it now, if one does.</summary>
    private WordClick? WordClick => ActiveWorkspace.Kind == WorkspaceKind.Reading &&
        ContentCommands.OfType<ITextClickCommand>().FirstOrDefault( command => command.AnswersClicks ) is { } answering
            ? new( answering.ClickHelp, () => AnswerWordClick( answering ) ) : null;

    Task<T> IContentCommandHost.ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( this, view );

    Task<string?> IContentCommandHost.PickAsync( string title, string[] patterns ) => PickLiveAsync( title, patterns );

    Task<bool> IContentCommandHost.OpenAsync( Uri address ) => _runtime.ExternalLinks.OpenAsync( this, address );

    void IAnchoredContentCommandHost.ShowBeside( DialogView view, ( int Start, int End ) range ) => ShowBesideText( view, range, false, static () => true );

    /// <param name="view">What stands beside the text.</param>
    /// <param name="range">The source range with its place.</param>
    /// <param name="above">Whether the view stands over the range rather than under it, where there is room.</param>
    /// <param name="current">Whether the range still means what the view is for, besides the book, the file and the workspace.</param>
    private void ShowBesideText( DialogView view, ( int Start, int End ) range, bool above, Func<bool> current )
    {
        var ( buffer, workspace ) = ( ActiveBuffer!, ActiveWorkspace.Kind );
        var text = buffer.Draft;
        // A place that is scrolled away leaves the view where the reader looks first.
        var ( target, area ) = Linked.PlaceOf( buffer, range.Start, range.End, Selections.UsesCode ) ??
            ( DocumentHost, new( DocumentHost.Bounds.Width / 3, DocumentHost.Bounds.Height / 3, 0, 0 ) );
        BesideText.Show( view, target, area, () => ReferenceEquals( ActiveBuffer, buffer ) && buffer.Draft == text && ActiveWorkspace.Kind == workspace && current(), above );
    }

    bool IAnchoredContentCommandHost.Offers( string command ) => OffersCommand( command );

    private bool OffersCommand( string command ) => HandlesCommand( command ) && CommandUnavailable( command ) is null;

    void IAnchoredContentCommandHost.Start( string command, ( int Start, int End )? range )
    {
        if ( range is { } place )
        {
            ContentEdits.SelectRange( place.Start, place.End );
        }
        StartCommand( command );
    }

    /// <summary>Attached before the clean screen, because Escape closes what stands beside the text first.</summary>
    private void AttachBesideText() => ContentControlsChanged += BesideText.Refresh;

    /// <summary>A click never interrupts a command that runs, and a second press takes the answer back before it is shown.</summary>
    private void AnswerWordClick( ITextClickCommand command )
    {
        if ( !_commandRouter.IsExecuting )
        {
            Events.Start( () => ContentEdits.RunAsync( command.Id, edit => command.AnswerClickAsync( Invocation( edit, () => edit.IsCurrent ) ) ) );
        }
    }

    private ContentCommandInvocation Invocation( IContentEdit edit, Func<bool> sourceIsCurrent ) =>
        new( this, edit.Text, edit.Anchor, edit.Active, sourceIsCurrent, edit.Report, edit.Cancellation );
}
