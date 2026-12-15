namespace Vipl.BookProof.App;

// TD-85 (#638, audit #527): the availability and refusal helpers every command family uses, beside the router binding.
public sealed partial class StudioWindow
{
    internal string? CommandUnavailable( string id ) => _commandRouter.Unavailable( id );

    internal bool HandlesCommand( string id ) => _commandRouter.HasHandler( id );

    /// <summary>Evaluate each action once for all of its current placements, including controls outside the ribbon.</summary>
    private void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string>? help = null )
    {
        foreach ( var id in ids )
        {
            if ( !Commands.TryGetValue( id, out var controls ) )
                continue;

            var reason = CommandUnavailable( id );
            var tip = help is null ? null : reason ?? help( id );
            foreach ( var control in controls )
            {
                control.IsEnabled = reason is null;
                if ( tip is not null )
                {
                    ToolTip.SetTip( control, tip );
                }
            }
        }
    }

    /// <summary>Shows why an action cannot run now and reports whether it was refused.</summary>
    private bool Refused( string? reason )
    {
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
        }

        return reason is not null;
    }

    private bool CommandRefused( string id ) => Refused( CommandUnavailable( id ) );

    private string? RevisionUnavailable() => Session.Project.After is null ? ControlsText.OpenARevisionEPUBFirst : null;
}
