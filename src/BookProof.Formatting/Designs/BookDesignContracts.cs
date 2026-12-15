using Vipl.BookProof.Core;

namespace Vipl.BookProof.Formatting;

/// <summary>What the design editor starts from: a capture of the book, a copy of the selected design, or the design itself.</summary>
public enum BookDesignEdit
{
    New,
    Modify,
    Duplicate
}

/// <summary>A palette Book colors offers: the key that applies it and the name the user reads.</summary>
public sealed record BookPaletteOption( string Key, string Name );

/// <summary>
/// The questions the book designs ask their user. Every answer is the user's choice, or <see langword="null"/> (or
/// <see langword="false"/>) when the user cancelled; a dialog changes nothing itself.
/// </summary>
public interface IBookDesignDialogs
{
    Task<BookTheme?> DefineDesignAsync( BookTheme initial, bool create );

    Task<string?> RenameDesignAsync( BookTheme design );

    Task<bool> ImportDesignAsync( BookDesignImport import );

    Task PreviewDesignAsync( BookTheme design );

    Task<BookDesignPalette?> CustomPaletteAsync( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames );

    Task<string?> ChoosePaletteAsync( IReadOnlyList<BookPaletteOption> palettes );
}

/// <summary>
/// What the book designs need from the workspace that hosts them beyond a style target: the design selected in the
/// gallery and the design files. The host owns the gallery, the pickers and the write guard.
/// </summary>
public interface IBookDesignHost : IStyleTargetHost
{
    /// <summary>The id of the design selected in the gallery; none selects the first design of the catalog.</summary>
    string? CandidateDesign { get; set; }

    Task<string?> PickDesignAsync();

    Task<string?> SaveDesignPathAsync( string designName );

    Task<string> ReadDesignAsync( string path, CancellationToken cancellation );

    /// <summary>Writes the design under the host's write guard and reports <paramref name="written"/> when it succeeded.</summary>
    Task WriteDesignAsync( BookTheme design, string path, string written );
}
