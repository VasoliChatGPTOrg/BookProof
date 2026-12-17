using System.Text;
using System.Text.Json;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

/// <summary>Immutable feature data that participates in document history and source relocation.</summary>
public interface IProjectSection
{
    long HistoryBytes { get; }
    bool InManifest { get; }

    byte[]? Write();

    IProjectSection Unplaced( BookSide side );

    IProjectSection? Relocate( Func<CitationAnchor, CitationAnchor?> move );
}

public interface IProjectSection<out T> : IProjectSection where T : class, IProjectSection<T>
{
    static abstract string Entry { get; }

    static virtual bool Manifest => false;

    bool IProjectSection.InManifest => T.Manifest;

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

    private Dictionary<string, JsonElement>? SectionSettings()
    {
        var settings = _additionalSettings;
        foreach ( var ( key, section ) in Sections.Items )
        {
            if ( !section.InManifest )
                continue;
            if ( ReferenceEquals( settings, _additionalSettings ) )
            {
                settings = new( _additionalSettings ?? [], StringComparer.OrdinalIgnoreCase );
            }
            if ( section.Write() is { } content )
            {
                settings![ key ] = JsonElement.Parse( content );
            }
            else
            {
                settings!.Remove( key );
            }
        }
        return settings;
    }

    private ImmutableArray<byte> ManifestContent( string key )
    {
        foreach ( var ( name, value ) in _additionalSettings ?? [] )
        {
            if ( name.Equals( key, StringComparison.OrdinalIgnoreCase ) )
                return [ .. Encoding.UTF8.GetBytes( value.GetRawText() ) ];
        }
        return default;
    }


    /// <summary>Only an installed owner interprets its entry. Other editions keep the original bytes.</summary>
    public T Section<T>() where T : class, IProjectSection<T>
    {
        var key = T.Entry;
        if ( Sections.Items.TryGetValue( key, out var current ) )
            return ( T ) current;
        if ( !ValidModuleName( key ) || !T.Manifest && !key.EndsWith( ".json", StringComparison.Ordinal ) ||
             T.Manifest && ProjectJson.Default.ProjectManifest.Properties.Any( property => property.Name.Equals( key, StringComparison.OrdinalIgnoreCase ) ) ||
             key.Equals( ManifestEntry, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new ArgumentException( nameof( T.Entry ) );
        }
        var value = T.Read( T.Manifest ? ManifestContent( key ) : _additionalEntries.GetValueOrDefault( key ) );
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
        var revision = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        _history.Push( Capture( revision, CancellationToken.None ) with
        {
            Sections = Project.Sections,
            SectionsOnly = true
        } );
        Project.Sections = new( Project.Sections.Items.SetItem( T.Entry, updated ) );
        Touch();
    }
}
