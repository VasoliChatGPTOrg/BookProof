namespace Vipl.BookProof.App.Files;

/// <summary>The folder where workspaces keep crash recovery versions, apart from every project the user saves.</summary>
internal sealed record RecoveryLocation( string Root )
{
    internal static string DefaultRoot { get; } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "Recovery" );
}
