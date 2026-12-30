namespace Vipl.BookProof.App;

// TD-85 (#638, audit #527): the availability and refusal helpers every command family uses, beside the router binding.
public sealed partial class StudioWindow
{
    internal string? CommandUnavailable( string id ) => _commandRouter.Unavailable( id );

    internal bool HandlesCommand( string id ) => _commandRouter.HasHandler( id );

    private CommandPlacements PlacedCommands => field ??= new( _commandRouter, Commands,
        ( id, name, active ) => DescribeCommandState( id, name, active ) );

    private static string DescribeCommandState( string id, string name, bool? active )
    {
        var tip = CommandTip( id, name );
        return active is { } on ? UiText.Format( ControlsText.TwoPartDetail, tip, on ? ControlsText.CommandStateOn : ControlsText.CommandStateOff ) : tip;
    }

    private void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string>? help = null ) => PlacedCommands.Refresh( ids, help );

    private void ShowCommandToggle( string id, bool? isChecked, string? tip = null ) => PlacedCommands.ShowToggle( id, isChecked, tip );

    /// <summary>Shows why an action cannot run now and reports whether it was refused.</summary>
    private bool Refused( string? reason )
    {
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
            Announcer.Announce( AnnouncementTopic.Outcome, reason );
        }

        return reason is not null;
    }

    private bool CommandRefused( string id ) => Refused( CommandUnavailable( id ) );

    private string? RevisionUnavailable() => Session.Project.After is null ? ControlsText.OpenARevisionEPUBFirst : null;
}
