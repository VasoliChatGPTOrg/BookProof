namespace Vipl.BookProof.App.Files;

/// <summary>The folder of the system for what belongs to the user and not to a project: preferences, recovery versions and spare reports.</summary>
internal static class UserData
{
    /// <summary>
    /// Its full path, also while the folder does not exist. A new Linux account has no <c>~/.local/share</c> yet. .NET answers with an empty path
    /// then unless it is told not to look, and the files would go to the folder in which the program was started (#63).
    /// </summary>
    internal static string Folder => Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify );
}
