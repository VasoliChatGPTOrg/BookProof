internal sealed class GuiCase:IDisposable
{
    private readonly HashSet<Window> _windows = [ ];
    private readonly string _settings = StudioAppearance.SettingsPath;
    private readonly AppearancePreference _appearance = StudioAppearance.Current;
    internal string DirectoryPath
    {
        get;
    }
    internal GuiCase( string root )
    {
        DirectoryPath = Path.Combine( root, Guid.NewGuid( ).ToString( "N" ) );
        Directory.CreateDirectory( DirectoryPath );
        StudioAppearance.SettingsPath = Path.Combine( DirectoryPath, "appearance.json" );
        StudioAppearance.Apply( AppearancePreference.Light, false );
    }
    internal T Track<T>( T window ) where T:Window
    {
        _windows.Add( window );
        return window;
    }
    public void Dispose( )
    {
        try
        {
            foreach ( var window in _windows.Reverse( ) )
            {
                if ( window is StudioWindow studio )
                {
                    studio.CloseTestSession( );
                }
                else
                {
                    window.Close( );
                }
            }

            Dispatcher.UIThread.RunJobs( );
        }
        finally
        {
            StudioAppearance.SettingsPath = _settings;
            StudioAppearance.Apply( _appearance, false );
            Directory.Delete( DirectoryPath, true );
        }
    }
}
