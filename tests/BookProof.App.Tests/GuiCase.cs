namespace Vipl.BookProof.App.Tests;

/// <summary>What one check opens: its windows, its folder and the appearance it starts from.</summary>
internal sealed class GuiCase : IDisposable
{
    private readonly HashSet<Window> _windows = [];
    private readonly AppearancePreference _appearance = StudioAppearance.Current;

    internal string DirectoryPath { get; } = Directory.CreateTempSubdirectory( "bookproof-case-" ).FullName;

    internal GuiCase() => StudioAppearance.Show( AppearancePreference.Light );

    internal T Track<T>( T window ) where T : Window
    {
        _windows.Add( window );
        return window;
    }

    public void Dispose()
    {
        try
        {
            foreach ( var window in _windows.Reverse() )
            {
                if ( window is StudioWindow studio )
                {
                    studio.CloseTestSession();
                }
                else
                {
                    window.Close();
                }
            }

            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            StudioAppearance.Show( _appearance );
            Directory.Delete( DirectoryPath, true );
        }
    }
}
