using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>What to do when an added profile has the identity or the name of a kept one.</summary>
public enum PrintProfileCollision
{
    Replace, KeepBoth
}

/// <summary>
/// The person's kept profiles (presets). A book's project names the profile it prints with and carries its own copy,
/// so editing a preset never changes a project and a project opens the same on another computer. Every change returns a
/// new list, so a refused change leaves the kept profiles as they were.
/// </summary>
public static class PrintProfileLibrary
{
    public const int MaximumCount = 64;

    /// <summary>The kept profiles that share the identity or, ignoring case, the name of <paramref name="profile"/>.</summary>
    public static ImmutableArray<PrintProfile> Collisions( ImmutableArray<PrintProfile> kept, PrintProfile profile ) =>
        [ .. kept.Where( other => other.Id == profile.Id || string.Equals( other.Name, profile.Name, StringComparison.OrdinalIgnoreCase ) ) ];

    /// <summary>Keeps a profile. Replace takes the place of the colliding ones; KeepBoth gives it a new identity and a numbered name.</summary>
    /// <exception cref="InvalidDataException">The list is full.</exception>
    public static ImmutableArray<PrintProfile> Add( ImmutableArray<PrintProfile> kept, PrintProfile profile, PrintProfileCollision collision )
    {
        var colliding = Collisions( kept, profile );
        var next = collision == PrintProfileCollision.Replace ? kept.RemoveRange( colliding ) : kept;
        var added = collision == PrintProfileCollision.KeepBoth && !colliding.IsEmpty
            ? profile with
            {
                Id = PrintProfiles.NewId(),
                Name = FreeName( kept, profile.Name )
            }
            : profile;
        return next.Length >= MaximumCount
            ? throw new InvalidDataException( ErrorText.Format( PrintModelText.TooManyPrintProfiles, MaximumCount ) )
            : next.Add( added );
    }

    /// <summary>A copy of a kept profile under a new identity and a numbered name, placed after it.</summary>
    public static ImmutableArray<PrintProfile> Duplicate( ImmutableArray<PrintProfile> kept, string id )
    {
        if ( kept.FirstOrDefault( profile => profile.Id == id ) is not { } original )
            return kept;
        if ( kept.Length >= MaximumCount )
        {
            throw new InvalidDataException( ErrorText.Format( PrintModelText.TooManyPrintProfiles, MaximumCount ) );
        }

        return kept.Insert( kept.IndexOf( original ) + 1, original with
        {
            Id = PrintProfiles.NewId(),
            Name = FreeName( kept, original.Name )
        } );
    }

    public static ImmutableArray<PrintProfile> Remove( ImmutableArray<PrintProfile> kept, string id ) => kept.RemoveAll( profile => profile.Id == id );

    /// <summary>The name with the lowest free number after it, shortened so the whole still fits a profile name.</summary>
    private static string FreeName( ImmutableArray<PrintProfile> kept, string name )
    {
        var taken = kept.Select( profile => profile.Name ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        return Enumerable.Range( 2, int.MaxValue - 2 )
            .Select( number => " " + number.ToString( CultureInfo.InvariantCulture ) )
            .Select( WithSuffix )
            .First( candidate => !taken.Contains( candidate ) );

        string WithSuffix( string suffix )
        {
            var length = Math.Min( name.Length, PrintProfiles.MaximumNameLength - suffix.Length );
            if ( length > 0 && length < name.Length && char.IsSurrogatePair( name, length - 1 ) )
            {
                length --;
            }

            return name[ .. length ].TrimEnd() + suffix;
        }
    }
}
