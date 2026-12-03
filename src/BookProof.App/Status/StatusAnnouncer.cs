using Avalonia.Automation;

namespace Vipl.BookProof.App.Status;

/// <summary>What an announcement reports; each topic is spoken again only when its own text changes.</summary>
internal enum AnnouncementTopic
{
    Save, Validation, Selection, Appearance
}

/// <summary>
/// The one polite live region of a workspace. Save, validation and change-selection results announce through it.
/// A burst of updates is spoken once, with the latest text of each topic, after updates pause for
/// <see cref="QuietPeriod"/>; text that a topic already spoke is not spoken again; and caret, scroll, zoom and
/// position status never announce, so typing and scrolling do not flood a screen reader.
/// </summary>
internal sealed class StatusAnnouncer : IDisposable
{
    /// <summary>How long updates must pause before the latest ones are spoken.</summary>
    internal static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds( 600 );

    private readonly LatestOperation _quiet = new();
    private readonly Dictionary<AnnouncementTopic, string> _spoken = [];
    private readonly SortedDictionary<AnnouncementTopic, string> _pending = [];

    internal StatusAnnouncer()
    {
        Region = new TextBlock
        {
            Classes = { "studio-live-announcement" },
            IsHitTestVisible = false
        };
        AutomationProperties.SetLiveSetting( Region, AutomationLiveSetting.Polite );
    }

    /// <summary>The visually hidden element whose name screen readers announce.</summary>
    internal TextBlock Region { get; }

    internal int SpokenCount { get; private set; }

    /// <summary>The wait for the current quiet period; it completes when the pending updates are spoken or replaced.</summary>
    internal Task PendingAnnouncement { get; private set; } = Task.CompletedTask;

    internal void Announce( AnnouncementTopic topic, string message )
    {
        if ( _spoken.GetValueOrDefault( topic ) == message && !_pending.ContainsKey( topic ) )
            return;
        _pending[ topic ] = message;
        PendingAnnouncement = SpeakAfterQuietPeriodAsync( _quiet.Begin() );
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

        Speak();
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

        var text = changed.Select( entry => entry.Value ).Aggregate( ( first, next ) => UiText.Format( UiText.TwoPartDetail, first, next ) );
        Region.Text = text;
        AutomationProperties.SetName( Region, text );
        SpokenCount ++;
    }

    public void Dispose() => _quiet.Dispose();
}
