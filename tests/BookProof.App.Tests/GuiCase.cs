namespace Vipl.BookProof.App.Tests;

internal sealed class GuiCase : IDisposable
{
    private readonly HashSet<Window> _windows = [];
    private readonly AppearancePreference _appearance = StudioAppearance.Current;

    internal string DirectoryPath { get; }

    internal GuiCase( string root )
    {
        DirectoryPath = Path.Combine( root, Guid.NewGuid().ToString( "N" ) );
        Directory.CreateDirectory( DirectoryPath );
        StudioAppearance.Show( AppearancePreference.Light );
    }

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
