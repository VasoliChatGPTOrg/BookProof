using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vipl.BookProof.PrintSetup;

/// <summary>The functions of the Windows spooler and of GDI that <see cref="WindowsPrinters"/> prints with; their marshalling is generated at compile time.</summary>
[ SupportedOSPlatform( "windows" ) ]
internal static partial class WindowsPrinting
{
    /// <summary>The driver name every printer has for GDI.</summary>
    internal const string Spooler = "WINSPOOL";

    /// <summary>Which printers are listed (PRINTER_ENUM_LOCAL and PRINTER_ENUM_CONNECTIONS), and how much of each (PRINTER_INFO_4).</summary>
    internal const int LocalAndConnected = 0x2 | 0x4, NamesOnly = 4;

    /// <summary>What a driver is asked for: DC_PAPERS, DC_PAPERSIZE, DC_DUPLEX and DC_PAPERNAMES.</summary>
    internal const short PaperNumbers = 2, PaperSizes = 3, TurnsPaper = 7, PaperNames = 16;

    internal const int PaperNameLength = 64;

    /// <summary>DM_OUT_BUFFER and DM_IN_BUFFER.</summary>
    private const int ReadsMode = 2, MergesMode = 8;

    /// <summary>HORZRES, VERTRES, LOGPIXELSX, LOGPIXELSY, PHYSICALWIDTH, PHYSICALHEIGHT, PHYSICALOFFSETX and PHYSICALOFFSETY.</summary>
    private const int PrintableWidth = 8, PrintableHeight = 10, PerInchAcross = 88, PerInchDown = 90, PaperWidth = 110, PaperHeight = 111, OffsetX = 112, OffsetY = 113;

    /// <summary>The structure StartDocW takes: its size, the name of the job, a file instead of the printer, a data type and flags.</summary>
    [ StructLayout( LayoutKind.Sequential ) ]
    private struct JobInfo
    {
        internal int Size;
        internal nint Name, Output, DataType;
        internal int Flags;
    }

    internal static PrinterDevice Device( nint device )
    {
        return new( new( Value( PerInchAcross ), Value( PerInchDown ) ),
            new( Value( PaperWidth ), Value( PaperHeight ) ),
            new( Value( OffsetX ), Value( OffsetY ), Value( PrintableWidth ), Value( PrintableHeight ) ) );

        int Value( int what ) => GetDeviceCaps( device, what );
    }

    /// <summary>What a driver lists, as values of which each entry has <paramref name="perEntry"/>; empty where it lists nothing.</summary>
    internal static T[] Values<T>( string printer, short capability, int perEntry ) where T : unmanaged
    {
        var count = DeviceCapabilities( printer, null, capability, null, 0 );
        if ( count <= 0 )
            return [];

        var bytes = new byte[ count * perEntry * Unsafe.SizeOf<T>() ];
        return DeviceCapabilities( printer, null, capability, bytes, 0 ) == count ? [ .. MemoryMarshal.Cast<byte, T>( bytes ) ] : [];
    }

    /// <summary>The settings of the printer, with changes its driver has checked and completed.</summary>
    internal static byte[] Mode( string printer, Action<byte[]>? change = null )
    {
        Check( OpenPrinter( printer, out var handle, 0 ) );
        try
        {
            var mode = new byte[ Math.Max( DocumentProperties( 0, handle, printer, null, null, 0 ), 0 ) ];
            if ( mode.Length == 0 || DocumentProperties( 0, handle, printer, mode, null, ReadsMode ) < 0 )
            {
                throw new Win32Exception();
            }
            if ( change is null )
                return mode;

            change( mode );
            var merged = new byte[ mode.Length ];
            return DocumentProperties( 0, handle, printer, merged, mode, ReadsMode | MergesMode ) < 0 ? throw new Win32Exception() : merged;
        }
        finally
        {
            ClosePrinter( handle );
        }
    }

    internal static void Start( nint device, string title )
    {
        JobInfo info = new()
        {
            Size = Marshal.SizeOf<JobInfo>(),
            Name = Marshal.StringToHGlobalUni( title )
        };
        try
        {
            Check( StartDoc( device, info ) );
        }
        finally
        {
            Marshal.FreeHGlobal( info.Name );
        }
    }

    /// <summary>GDI's print functions answer with a positive number.</summary>
    internal static void Check( int answer ) => Check( answer > 0 );

    private static void Check( bool done )
    {
        if ( !done )
        {
            throw new Win32Exception();
        }
    }

    [ LibraryImport( "winspool.drv", EntryPoint = "EnumPrintersW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
    [ return: MarshalAs( UnmanagedType.Bool ) ]
    internal static partial bool EnumPrinters( int flags, string? server, int level, nint rows, int size, out int needed, out int count );

    [ LibraryImport( "winspool.drv", EntryPoint = "GetDefaultPrinterW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
    [ return: MarshalAs( UnmanagedType.Bool ) ]
    internal static partial bool GetDefaultPrinter( [ Out ] char[] name, ref int length );

    [ LibraryImport( "winspool.drv", EntryPoint = "DeviceCapabilitiesW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
    internal static partial int DeviceCapabilities( string printer, string? port, short capability, [ In, Out ] byte[]? values, nint mode );

    [ LibraryImport( "winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
    [ return: MarshalAs( UnmanagedType.Bool ) ]
    private static partial bool OpenPrinter( string printer, out nint handle, nint defaults );

    [ LibraryImport( "winspool.drv" ) ]
    private static partial void ClosePrinter( nint handle );

    [ LibraryImport( "winspool.drv", EntryPoint = "DocumentPropertiesW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
    private static partial int DocumentProperties( nint window, nint handle, string printer, [ In, Out ] byte[]? answer, [ In, Out ] byte[]? asked, int what );

    [ LibraryImport( "gdi32.dll", EntryPoint = "CreateDCW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
    internal static partial nint CreateDeviceContext( string driver, string printer, string? port, [ In, Out ] byte[] mode );

    [ LibraryImport( "gdi32.dll", EntryPoint = "DeleteDC" ) ]
    internal static partial int DeleteDeviceContext( nint device );

    [ LibraryImport( "gdi32.dll" ) ]
    private static partial int GetDeviceCaps( nint device, int what );

    [ LibraryImport( "gdi32.dll", EntryPoint = "StartDocW", SetLastError = true ) ]
    private static partial int StartDoc( nint device, in JobInfo job );

    [ LibraryImport( "gdi32.dll", SetLastError = true ) ]
    internal static partial int StartPage( nint device );

    [ LibraryImport( "gdi32.dll", SetLastError = true ) ]
    internal static partial int EndPage( nint device );

    [ LibraryImport( "gdi32.dll", SetLastError = true ) ]
    internal static partial int EndDoc( nint device );

    [ LibraryImport( "gdi32.dll" ) ]
    internal static partial int AbortDoc( nint device );
}
