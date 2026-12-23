# The Windows side of native-desktop.cjs (#63): one JSON request a line on the standard input, one JSON answer a line.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class Desktop
{
    private delegate bool Visit( IntPtr window, IntPtr state );
    [ DllImport( "user32.dll" ) ] private static extern bool EnumWindows( Visit visit, IntPtr state );
    [ DllImport( "user32.dll" ) ] private static extern bool IsWindowVisible( IntPtr window );
    [ DllImport( "user32.dll" ) ] private static extern IntPtr GetForegroundWindow();
    [ DllImport( "user32.dll" ) ] private static extern IntPtr GetWindow( IntPtr window, uint relation );
    [ DllImport( "user32.dll" ) ] private static extern uint GetWindowThreadProcessId( IntPtr window, out uint process );
    [ DllImport( "user32.dll", EntryPoint = "GetWindowLongPtrW" ) ] private static extern IntPtr GetWindowLongPtr( IntPtr window, int index );
    [ DllImport( "user32.dll", CharSet = CharSet.Unicode ) ] private static extern int GetWindowTextW( IntPtr window, StringBuilder text, int length );
    [ DllImport( "user32.dll" ) ] private static extern bool SetForegroundWindow( IntPtr window );
    [ DllImport( "dwmapi.dll" ) ] private static extern int DwmGetWindowAttribute( IntPtr window, int attribute, out Edges value, int size );
    [ StructLayout( LayoutKind.Sequential ) ] private struct Edges { public int Left, Top, Right, Bottom; }
    private const int VisibleFrame = 9;
    private const uint Owner = 4;
    private const int ExtendedStyle = -20;
    private const long ToolWindow = 0x80, AppWindow = 0x40000;

    public static bool Activate( long window ) => SetForegroundWindow( new( window ) );

    // The rectangle of a window also counts the invisible borders for its resizing. The visible frame does not.
    public static int[] Place( long window ) => DwmGetWindowAttribute( new( window ), VisibleFrame, out var edges, Marshal.SizeOf<Edges>() ) == 0
        ? new[] { edges.Left, edges.Top, edges.Right, edges.Bottom } : throw new InvalidOperationException( "The window has no visible frame" );

    public static List<Dictionary<string, object>> Windows( uint process )
    {
        var found = new List<Dictionary<string, object>>();
        EnumWindows( ( window, _ ) =>
        {
            GetWindowThreadProcessId( window, out var id );
            if ( id != process || !IsWindowVisible( window ) ) return true;
            var title = new StringBuilder( 512 );
            GetWindowTextW( window, title, title.Capacity );
            var style = GetWindowLongPtr( window, ExtendedStyle ).ToInt64();
            var owned = GetWindow( window, Owner ) != IntPtr.Zero;
            found.Add( new() { [ "id" ] = window.ToInt64(), [ "title" ] = title.ToString(), [ "active" ] = GetForegroundWindow() == window, [ "owned" ] = owned,
                [ "inTaskbar" ] = ( style & AppWindow ) != 0 || ( !owned && ( style & ToolWindow ) == 0 ) } );
            return true;
        }, IntPtr.Zero );
        return found;
    }
}
'@
while ($null -ne ($line = [Console]::In.ReadLine())) {
  $request = $line | ConvertFrom-Json
  $answer = switch ($request.command) {
    'windows' { , [Desktop]::Windows([uint32]$request.value) }
    'keys' { [System.Windows.Forms.SendKeys]::SendWait($request.value); $true }
    # The system lets a process that has just sent a key bring a window to the front.
    'activate' { [System.Windows.Forms.SendKeys]::SendWait('%'); [Desktop]::Activate($request.value) }
    'place' {
      $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
      @{window = [Desktop]::Place($request.value); screen = @($area.Left, $area.Top, $area.Right, $area.Bottom)}
    }
    'picture' {
      $area = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
      $picture = [System.Drawing.Bitmap]::new($area.Width, $area.Height)
      $graphics = [System.Drawing.Graphics]::FromImage($picture)
      $graphics.CopyFromScreen($area.Location, [System.Drawing.Point]::Empty, $area.Size)
      $picture.Save($request.value)
      $graphics.Dispose(); $picture.Dispose(); $true
    }
  }
  [Console]::Out.WriteLine((ConvertTo-Json -InputObject $answer -Compress -Depth 4 -EscapeHandling EscapeNonAscii))
}
