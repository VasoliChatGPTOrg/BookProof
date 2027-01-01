using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Threading;

namespace Vipl.BookProof.Shell;

public enum AssistantRead
{
    DocumentCount, BookTitle
}

public enum AssistantPermission
{
    Never, Ask, Allow
}

public sealed record AssistantActivity( AssistantRead Command, bool Granted );

/// <summary>
/// Host-side controls. Only the returned read delegate goes to a connected assistant.
/// The host obtains connection consent first and disconnects on loss of connectivity.
/// </summary>
public sealed class AssistantAccess
{
    private const int ActivityLimit = 100;

    private sealed class Privacy
    {
        public bool Hidden { get; set; }
        public long Revision { get; set; }
        public Queue<AssistantActivity> Activity { get; } = new();
    }

    // All windows showing the same book must agree, without keeping closed books alive.
    private static readonly ConditionalWeakTable<Book, Privacy> Books = new();
    private readonly ShellSession _view;
    private readonly Dictionary<AssistantRead, AssistantPermission> _overrides = [];
    private long _connection;
    private long _consent;
    private bool _asking;

    internal AssistantAccess( ShellSession view ) => _view = view;

    private Book? Current => _view.Editing is { Workspace.PdfFocused: false } session ? session.BookFor( session.Workspace.ActiveSide ) : null;

    private Privacy? Active => Current is { } book ? Books.GetOrCreateValue( book ) : null;

    public bool Available => Current is not null;

    public async Task EditPrivacyAsync( Func<Task<bool?>> edit )
    {
        ArgumentNullException.ThrowIfNull( edit );
        if ( Active is not { } privacy )
            return;
        var revision = privacy.Revision;
        if ( await edit() is { } hidden && Active == privacy && privacy.Revision == revision )
        {
            Hidden = hidden;
        }
    }

    public bool Hidden
    {
        get => Active?.Hidden == true;
        set
        {
            if ( Active is not { } privacy || privacy.Hidden == value )
                return;
            privacy.Hidden = value;
            privacy.Revision ++;
        }
    }

    public IReadOnlyList<AssistantActivity> Activity => Active?.Activity.ToArray() ?? [];

    public void SetOverride( AssistantRead command, AssistantPermission? permission )
    {
        InvalidateConsent();
        if ( permission is { } rule )
        {
            _overrides[ command ] = rule;
        }
        else
        {
            _overrides.Remove( command );
        }
    }

    internal void InvalidateConsent() => _consent ++;

    public void Disconnect()
    {
        _connection ++;
        _asking = false;
        _overrides.Clear();
    }

    public Func<AssistantRead, Task<string?>>? Connect( AssistantPermission read, Func<AssistantRead, Task<bool>> askOnce )
    {
        ArgumentNullException.ThrowIfNull( askOnce );
        Disconnect();
        if ( Active is not { Hidden: false } privacy )
            return null;
        var connection = _connection;
        return RequestAsync;

        async Task<string?> RequestAsync( AssistantRead command )
        {
            Dispatcher.UIThread.VerifyAccess();
            if ( connection != _connection || privacy != Active || privacy.Hidden || _asking || !Enum.IsDefined( command ) )
                return null;

            var rule = _overrides.GetValueOrDefault( command, read );
            var granted = rule == AssistantPermission.Allow;
            if ( rule == AssistantPermission.Ask )
            {
                var session = _view.Editing!;
                var workspace = session.Workspace;
                var stamp = ( _consent, privacy.Revision, session.ChangeVersion, workspace.ActiveWorkspace, workspace.ActivePath );
                _asking = true;
                try
                {
                    granted = await askOnce( command );
                }
                finally
                {
                    if ( connection == _connection )
                    {
                        _asking = false;
                    }
                }
                if ( connection != _connection || privacy != Active ||
                    stamp != ( _consent, privacy.Revision, session.ChangeVersion, workspace.ActiveWorkspace, workspace.ActivePath ) )
                    return null;
            }

            var result = granted ? command switch
            {
                AssistantRead.DocumentCount => Current!.Documents.Count.ToString( CultureInfo.InvariantCulture ),
                // Book.Title falls back to a filename, which is outside the metadata grant.
                AssistantRead.BookTitle => Current!.Metadata.FirstOrDefault( item => item.Name == "title" )?.Value,
                _ => null
            } : null;
            if ( privacy.Activity.Count >= ActivityLimit )
            {
                privacy.Activity.Dequeue();
            }
            privacy.Activity.Enqueue( new( command, result is not null ) );
            return result;
        }
    }
}
