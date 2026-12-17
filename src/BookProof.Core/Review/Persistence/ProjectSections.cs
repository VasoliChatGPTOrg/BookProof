namespace Vipl.BookProof.Core;

/// <summary>Immutable feature data that participates in document history and source relocation.</summary>
public interface IProjectSection
{
    long HistoryBytes { get; }

    byte[]? Write();

    IProjectSection Unplaced( BookSide side );

    IProjectSection? Relocate( Func<CitationAnchor, CitationAnchor?> move );
}

public interface IProjectSection<T> : IProjectSection where T : class, IProjectSection<T>
{
    static abstract string Entry { get; }

    static abstract T Read( ImmutableArray<byte> content );

    void Validate();
}

internal sealed record ProjectSections( ImmutableDictionary<string, IProjectSection> Items )
{
    internal long HistoryBytes => Items.Values.Sum( item => item.HistoryBytes );

    internal ProjectSections? Update( Func<IProjectSection, IProjectSection?> transform )
    {
        var items = Items;
        foreach ( var ( key, current ) in Items )
        {
            if ( transform( current ) is { } changed )
            {
                items = items.SetItem( key, changed );
            }
        }
        return ReferenceEquals( items, Items ) ? null : new( items );
    }
}

public sealed partial class ReviewProject
{
    internal ProjectSections Sections { get; set; } = new( ImmutableDictionary<string, IProjectSection>.Empty );

    /// <summary>Only an installed owner interprets its entry. Other editions keep the original bytes.</summary>
    public T Section<T>() where T : class, IProjectSection<T>
    {
        var key = T.Entry;
        if ( Sections.Items.TryGetValue( key, out var current ) )
            return ( T ) current;
        if ( !ValidModuleName( key ) || !key.EndsWith( ".json", StringComparison.Ordinal ) ||
             key.Equals( ManifestEntry, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new ArgumentException( nameof( T.Entry ) );
        }
        var value = T.Read( _additionalEntries.GetValueOrDefault( key ) );
        value.Validate();
        Sections = new( Sections.Items.Add( key, value ) );
        return value;
    }
}

public sealed partial class EditingSession
{
    /// <summary>Commit one feature edit without applying outstanding document drafts.</summary>
    public void ChangeSection<T>( T expected, T updated, string staleMessage ) where T : class, IProjectSection<T>
    {
        ArgumentNullException.ThrowIfNull( updated );
        if ( !ReferenceEquals( expected, Project.Section<T>() ) )
        {
            throw new BookOperationRefusedException( staleMessage );
        }
        updated.Validate();
        if ( expected.Equals( updated ) )
            return;
        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        _history.Push( Capture( revision, CancellationToken.None ) with
        {
            Sections = Project.Sections,
            SectionsOnly = true
        } );
        Project.Sections = new( Project.Sections.Items.SetItem( T.Entry, updated ) );
        Touch();
    }
}
