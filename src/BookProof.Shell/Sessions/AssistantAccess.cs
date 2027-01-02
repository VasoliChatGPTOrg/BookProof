using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell;

public enum AssistantRead
{
    DocumentCount, BookTitle
}

public enum AssistantPermission
{
    Never, Ask, Allow
}

/// <summary>Book settings can restrict a connected reader, never grant it additional access.</summary>
public enum AssistantLimit
{
    Connection, Ask, Block
}

public sealed record AssistantPrivacySettings( bool Hidden, AssistantLimit BookTitle = AssistantLimit.Connection, AssistantLimit DocumentCount = AssistantLimit.Connection )
{
    internal AssistantPermission Restrict( AssistantRead command, AssistantPermission permission )
    {
        var limit = command == AssistantRead.BookTitle ? BookTitle : DocumentCount;
        return limit switch
        {
            AssistantLimit.Connection => permission,
            AssistantLimit.Ask when permission == AssistantPermission.Allow => AssistantPermission.Ask,
            AssistantLimit.Ask => permission,
            _ => AssistantPermission.Never
        };
    }
}

/// <summary>The host supplies a provider name and a credential-free origin. A read never authorizes a book change.</summary>
public sealed record AssistantEndpoint( string Actor, Uri Destination );

/// <summary>The complete read scope is one metadata field or the document count on one side of the current book.</summary>
public sealed record AssistantReadRequest( AssistantEndpoint Endpoint, BookSide Side, AssistantRead Command );

public sealed record AssistantActivity( AssistantReadRequest Request, bool Granted );

/// <summary>
/// Host-side controls. Only the returned read delegate goes to a connected assistant.
/// The host obtains connection consent first and disconnects on loss of connectivity.
/// </summary>
public sealed class AssistantAccess
{
    private const int ActivityLimit = 100;

    private sealed class Privacy
    {
        public AssistantPrivacySettings Settings { get; set; } = new( false );
        public long Revision { get; set; }
        public Queue<AssistantActivity> Activity { get; } = new();
    }

    // All windows showing the same book must agree, without keeping closed books alive.
    private static readonly ConditionalWeakTable<Book, Privacy> Books = new();
    private readonly ShellSession _view;
    private readonly Dictionary<AssistantRead, AssistantPermission> _overrides = [];
    private ( Privacy Book, BookSide Side )? _connected;
    private long _connection;
    private long _consent;
    private bool _asking;

    internal AssistantAccess( ShellSession view ) => _view = view;

    private Book? Current => _view.Editing is { Workspace.PdfFocused: false } session ? session.BookFor( session.Workspace.ActiveSide ) : null;

    private Privacy? Active => Current is { } book ? Books.GetOrCreateValue( book ) : null;

    public bool Available => Current is not null;

    public AssistantPrivacySettings Settings => Active?.Settings ?? new( true );

    public async Task EditPrivacyAsync( Func<Task<AssistantPrivacySettings?>> edit )
    {
        ArgumentNullException.ThrowIfNull( edit );
        if ( Active is not { } privacy )
            return;
        var revision = ( privacy.Revision, _consent );
        if ( await edit() is { } settings && Active == privacy && ( privacy.Revision, _consent ) == revision && privacy.Settings != settings )
        {
            privacy.Settings = settings;
            privacy.Revision ++;
        }
    }

    public bool Hidden
    {
        get => Active?.Settings.Hidden == true;
        set
        {
            if ( Active is not { } privacy || privacy.Settings.Hidden == value )
                return;
            privacy.Settings = privacy.Settings with
            {
                Hidden = value
            };
            privacy.Revision ++;
        }
    }

    public IReadOnlyList<AssistantActivity> Activity => Active?.Activity.ToArray() ?? [];

    public void SetOverride( AssistantRead command, AssistantPermission? permission )
    {
        _consent ++;
        if ( permission is { } rule )
        {
            _overrides[ command ] = rule;
        }
        else
        {
            _overrides.Remove( command );
        }
    }

    internal void OnSessionChanged()
    {
        _consent ++;
        if ( _connected is { } target && ( target.Book != Active || target.Side != _view.Editing?.Workspace.ActiveSide ) )
        {
            Disconnect();
        }
    }

    public void Disconnect()
    {
        _connected = null;
        _connection ++;
        _asking = false;
        _overrides.Clear();
    }

    public Func<AssistantRead, Task<string?>>? Connect( AssistantEndpoint endpoint, AssistantPermission read, Func<AssistantReadRequest, Task<bool>> askOnce )
    {
        ArgumentNullException.ThrowIfNull( endpoint );
        ArgumentNullException.ThrowIfNull( askOnce );
        Disconnect();
        if ( string.IsNullOrWhiteSpace( endpoint.Actor ) ||
            endpoint.Destination is not { IsAbsoluteUri: true, Scheme: "https", UserInfo.Length: 0, AbsolutePath: "/", Query.Length: 0, Fragment.Length: 0 } ||
            Active is not { Settings.Hidden: false } privacy )
            return null;
        var side = _view.Editing!.Workspace.ActiveSide;
        _connected = ( privacy, side );
        var connection = _connection;
        return RequestAsync;

        async Task<string?> RequestAsync( AssistantRead command )
        {
            Dispatcher.UIThread.VerifyAccess();
            if ( connection != _connection || privacy != Active || side != _view.Editing?.Workspace.ActiveSide || privacy.Settings.Hidden || _asking || !Enum.IsDefined( command ) )
                return null;

            var session = _view.Editing!;
            var workspace = session.Workspace;
            var request = new AssistantReadRequest( endpoint, workspace.ActiveSide, command );
            var rule = privacy.Settings.Restrict( command, _overrides.GetValueOrDefault( command, read ) );
            var granted = rule == AssistantPermission.Allow;
            if ( rule == AssistantPermission.Ask )
            {
                var stamp = ( _consent, privacy.Revision, session.ChangeVersion, workspace.ActiveSide, workspace.ActiveWorkspace, workspace.ActivePath );
                _asking = true;
                try
                {
                    granted = await askOnce( request );
                }
                finally
                {
                    if ( connection == _connection )
                    {
                        _asking = false;
                    }
                }
                if ( connection != _connection || privacy != Active ||
                    stamp != ( _consent, privacy.Revision, session.ChangeVersion, workspace.ActiveSide, workspace.ActiveWorkspace, workspace.ActivePath ) )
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
            privacy.Activity.Enqueue( new( request, result is not null ) );
            return result;
        }
    }
}
