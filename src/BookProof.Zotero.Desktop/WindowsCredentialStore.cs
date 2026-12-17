using Vipl.BookProof.Zotero.Desktop.Localization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Zotero.Desktop;

/// <summary>
/// Keeps secrets as generic credentials of the signed-in user in Windows Credential Manager, which protects them with
/// DPAPI. A credential is kept on this computer only and never roams with the profile. Each is named by its
/// <see cref="CredentialIdentity.QualifiedName"/>, so the store reads, replaces and removes only BookProof's own entries.
/// </summary>
[ SupportedOSPlatform( "windows" ) ]
internal sealed partial class WindowsCredentialStore : NativeCredentialStore
{
    /// <summary>CRED_TYPE_GENERIC: a credential only the application that wrote it interprets.</summary>
    private const uint GenericCredential = 1;

    /// <summary>CRED_PERSIST_LOCAL_MACHINE: kept for this user on this computer across sign-ins, never roamed.</summary>
    private const uint PersistOnThisComputer = 2;

    /// <summary>ERROR_NOT_FOUND: no credential has the name.</summary>
    private const int NotFound = 1168;

    /// <summary>CRED_MAX_CREDENTIAL_BLOB_SIZE: the largest secret Credential Manager keeps.</summary>
    private const int MaximumSecretBytes = 5 * 512;

    protected override string? Read( CredentialIdentity identity )
    {
        if ( !NativeMethods.CredReadW( identity.QualifiedName, GenericCredential, 0, out var pointer ) )
        {
            var error = Marshal.GetLastPInvokeError();
            return error == NotFound ? null : throw Refused( error );
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>( pointer );
            return credential.CredentialBlobSize == 0 ? "" : Marshal.PtrToStringUni( credential.CredentialBlob, credential.CredentialBlobSize / sizeof( char ) );
        }
        finally
        {
            NativeMethods.CredFree( pointer );
        }
    }

    protected override void Write( CredentialIdentity identity, string secret )
    {
        var secretBytes = Encoding.Unicode.GetBytes( secret );
        if ( secretBytes.Length > MaximumSecretBytes )
        {
            throw new CredentialStoreException( ZoteroDesktopErrors.CredentialStoreRefused );
        }

        var target = Marshal.StringToHGlobalUni( identity.QualifiedName );
        var account = Marshal.StringToHGlobalUni( identity.Account );
        var blob = Marshal.AllocHGlobal( Math.Max( secretBytes.Length, 1 ) );
        try
        {
            Marshal.Copy( secretBytes, 0, blob, secretBytes.Length );
            var credential = new NativeCredential
            {
                Type = GenericCredential,
                TargetName = target,
                CredentialBlobSize = secretBytes.Length,
                CredentialBlob = blob,
                Persist = PersistOnThisComputer,
                UserName = account
            };
            if ( !NativeMethods.CredWriteW( in credential, 0 ) )
            {
                throw Refused( Marshal.GetLastPInvokeError() );
            }
        }
        finally
        {
            // The copy of the secret in unmanaged memory is cleared before it is released.
            Marshal.Copy( new byte[ secretBytes.Length ], 0, blob, secretBytes.Length );
            Array.Clear( secretBytes );
            Marshal.FreeHGlobal( blob );
            Marshal.FreeHGlobal( account );
            Marshal.FreeHGlobal( target );
        }
    }

    protected override void Delete( CredentialIdentity identity )
    {
        if ( NativeMethods.CredDeleteW( identity.QualifiedName, GenericCredential, 0 ) )
            return;
        var error = Marshal.GetLastPInvokeError();
        if ( error != NotFound )
        {
            throw Refused( error );
        }
    }

    /// <summary>CREDENTIALW, with every pointer as an address so the structure is blittable.</summary>
    [ StructLayout( LayoutKind.Sequential ) ]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public nint TargetName;
        public nint Comment;
        public uint LastWrittenLow;
        public uint LastWrittenHigh;
        public int CredentialBlobSize;
        public nint CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public nint TargetAlias;
        public nint UserName;
    }

    /// <summary>The Credential Manager functions of advapi32; their marshalling is generated at compile time.</summary>
    private static partial class NativeMethods
    {
        private const string Library = "advapi32.dll";

        [ LibraryImport( Library, SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
        [ return: MarshalAs( UnmanagedType.Bool ) ]
        internal static partial bool CredReadW( string target, uint type, uint flags, out nint credential );

        [ LibraryImport( Library, SetLastError = true ) ]
        [ return: MarshalAs( UnmanagedType.Bool ) ]
        internal static partial bool CredWriteW( in NativeCredential credential, uint flags );

        [ LibraryImport( Library, SetLastError = true, StringMarshalling = StringMarshalling.Utf16 ) ]
        [ return: MarshalAs( UnmanagedType.Bool ) ]
        internal static partial bool CredDeleteW( string target, uint type, uint flags );

        [ LibraryImport( Library ) ]
        internal static partial void CredFree( nint buffer );
    }
}
