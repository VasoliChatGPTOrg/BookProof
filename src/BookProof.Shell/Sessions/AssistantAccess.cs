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
    private CancellationTokenSource? _local;
    private string? _client;

    public bool Listening => _local is not null;

    public string ConnectionStatus => !Listening ? ShellText.AssistantOffline :
        _client is null ? ShellText.AssistantWaiting : string.Join( " · ", ShellText.AssistantLocal, _client );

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
            if ( settings.Hidden )
            {
                Disconnect();
            }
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
        var local = _local;
        _local = null;
        _client = null;
        local?.Cancel();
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
        var request = Reader( privacy, read, askOnce );
        return command => request( endpoint, command );
    }

    /// <summary>Only the host may start a listener. A client name is a claim, never a credential or a grant.</summary>
    public async Task ListenAsync( Func<Task<bool>> consent,
        Func<Func<string, AssistantRead, CancellationToken, Task<string?>>, CancellationToken, Task> serve,
        Func<AssistantReadRequest, Task<bool>> askOnce )
    {
        if ( Listening || Active is not { Settings.Hidden: false } privacy )
            return;
        var stamp = ( privacy.Revision, _consent, _connection );
        if ( !await consent() || privacy != Active || stamp != ( privacy.Revision, _consent, _connection ) )
            return;

        Disconnect();
        using var source = new CancellationTokenSource();
        _local = source;
        var request = Reader( privacy, AssistantPermission.Ask, askOnce );
        try
        {
            await serve( ReadAsync, source.Token );
        }
        catch ( OperationCanceledException ) when ( source.IsCancellationRequested )
        {
            // The window, book or connection closed.
        }
        finally
        {
            if ( _local == source )
            {
                Disconnect();
            }
        }
        return;

        Task<string?> ReadAsync( string actor, AssistantRead command, CancellationToken token ) =>
            Dispatcher.UIThread.InvokeAsync( async () =>
            {
                if ( token.IsCancellationRequested || _local != source || string.IsNullOrWhiteSpace( actor ) )
                    return null;
                _client ??= actor;
                if ( _client != actor )
                    return null;
                var value = await request( new( actor, new( "mcp+stdio://localhost/" ) ), command );
                return token.IsCancellationRequested || _local != source ? null : value;
            } );
    }

    private Func<AssistantEndpoint, AssistantRead, Task<string?>> Reader( Privacy privacy, AssistantPermission read, Func<AssistantReadRequest, Task<bool>> askOnce )
    {
        var side = _view.Editing!.Workspace.ActiveSide;
        _connected = ( privacy, side );
        var connection = _connection;
        return RequestAsync;

        async Task<string?> RequestAsync( AssistantEndpoint endpoint, AssistantRead command )
        {
            Dispatcher.UIThread.VerifyAccess();
            if ( connection != _connection || privacy != Active || side != _view.Editing?.Workspace.ActiveSide || privacy.Settings.Hidden || _asking || !Enum.IsDefined( command ) )
                return null;

            var session = _view.Editing!;
            var workspace = session.Workspace;
            var request = new AssistantReadRequest( endpoint, workspace.ActiveSide, command );
            var rule = privacy.Settings.Restrict( command, Listening ? AssistantPermission.Ask : _overrides.GetValueOrDefault( command, read ) );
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
