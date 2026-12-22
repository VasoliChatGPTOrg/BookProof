using Avalonia.Automation;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell.Status;

/// <summary>What an announcement reports; each topic is spoken again only when its own text changes.</summary>
public enum AnnouncementTopic
{
    Save, Validation, Selection, Appearance
}

/// <summary>
/// The one polite live region of a workspace. Save, validation and change-selection results announce through it.
/// A burst of updates is spoken once, with the latest text of each topic, after updates pause for
/// <see cref="QuietPeriod"/>; text that a topic already spoke is not spoken again; and caret, scroll, zoom and
/// position status never announce, so typing and scrolling do not flood a screen reader.
/// </summary>
public sealed class StatusAnnouncer : IDisposable
{
    /// <summary>How long updates must pause before the latest ones are spoken.</summary>
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds( 600 );

    // Session: kept, it speaks the latest status of the window, whichever book it shows.
    private readonly LatestOperation _quiet = new();
    private readonly Dictionary<AnnouncementTopic, string> _spoken = [];
    private readonly SortedDictionary<AnnouncementTopic, string> _pending = [];

    public StatusAnnouncer()
    {
        Region = new TextBlock
        {
            Classes = { StudioClasses.LiveAnnouncement },
            IsHitTestVisible = false
        };
        AutomationProperties.SetLiveSetting( Region, AutomationLiveSetting.Polite );
    }

    /// <summary>The visually hidden element whose name screen readers announce.</summary>
    public TextBlock Region { get; }

    public int SpokenCount { get; private set; }

    public void Announce( AnnouncementTopic topic, string message )
    {
        if ( _spoken.GetValueOrDefault( topic ) == message && !_pending.ContainsKey( topic ) )
            return;
        _pending[ topic ] = message;
        _ = SpeakAfterQuietPeriodAsync( _quiet.Begin() );
    }

    private async Task SpeakAfterQuietPeriodAsync( LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        try
        {
            await Task.Delay( QuietPeriod, operation.Token );
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        if ( operation.IsCurrent )
        {
            Speak();
        }
    }

    private void Speak()
    {
        var changed = _pending.Where( entry => _spoken.GetValueOrDefault( entry.Key ) != entry.Value ).ToArray();
        _pending.Clear();
        if ( changed.Length == 0 )
            return;
        foreach ( var ( topic, message ) in changed )
        {
            _spoken[ topic ] = message;
        }

        var text = changed.Select( entry => entry.Value ).Aggregate( ( first, next ) => ControlsText.Format( ControlsText.TwoPartDetail, first, next ) );
        Region.Text = text;
        AutomationProperties.SetName( Region, text );
        SpokenCount ++;
    }

    public void Dispose() => _quiet.Dispose();
}
