using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Vipl.BookProof.Zotero.Desktop;

/// <summary>
/// Keeps secrets as generic passwords in the user's default macOS Keychain through the Security framework. An item's
/// service is <c>BookProof/</c> and the identity's service, and its account is the identity's account, so the store reads,
/// replaces and removes only BookProof's own items. macOS may ask the user to allow access; a refusal is reported, never
/// worked around.
/// </summary>
[ SupportedOSPlatform( "macos" ) ]
internal sealed partial class KeychainCredentialStore : NativeCredentialStore
{
    private const int Success = 0;

    /// <summary>errSecItemNotFound.</summary>
    private const int ItemNotFound = - 25300;

    protected override string? Read( CredentialIdentity identity )
    {
        var ( service, account ) = Names( identity );
        var status = NativeMethods.SecKeychainFindGenericPassword( 0, ( uint ) service.Length, service, ( uint ) account.Length, account, out var length, out var data, out var item );
        if ( status == ItemNotFound )
            return null;
        if ( status != Success )
        {
            throw Refused( status );
        }
        try
        {
            return Marshal.PtrToStringUTF8( data, ( int ) length );
        }
        finally
        {
            // Freeing the returned copy can fail only for a pointer the framework did not return.
            _ = NativeMethods.SecKeychainItemFreeContent( 0, data );
            NativeMethods.CFRelease( item );
        }
    }

    /// <summary>Replaces the item's password when the item exists, so its access settings stay as the user left them.</summary>
    protected override void Write( CredentialIdentity identity, string secret )
    {
        var ( service, account ) = Names( identity );
        var secretBytes = Encoding.UTF8.GetBytes( secret );
        try
        {
            var status = FindItem( service, account, out var item );
            switch ( status )
            {
                case Success:
                    try
                    {
                        status = NativeMethods.SecKeychainItemModifyAttributesAndData( item, 0, ( uint ) secretBytes.Length, secretBytes );
                    }
                    finally
                    {
                        NativeMethods.CFRelease( item );
                    }
                    break;
                case ItemNotFound:
                    status = NativeMethods.SecKeychainAddGenericPassword( 0, ( uint ) service.Length, service, ( uint ) account.Length, account, ( uint ) secretBytes.Length, secretBytes, out var added );
                    if ( status == Success )
                    {
                        NativeMethods.CFRelease( added );
                    }
                    break;
            }

            if ( status != Success )
            {
                throw Refused( status );
            }
        }
        finally
        {
            Array.Clear( secretBytes );
        }
    }

    protected override void Delete( CredentialIdentity identity )
    {
        var ( service, account ) = Names( identity );
        var status = FindItem( service, account, out var item );
        if ( status == ItemNotFound )
            return;
        if ( status != Success )
        {
            throw Refused( status );
        }
        try
        {
            status = NativeMethods.SecKeychainItemDelete( item );
        }
        finally
        {
            NativeMethods.CFRelease( item );
        }

        if ( status is not Success and not ItemNotFound )
        {
            throw Refused( status );
        }
    }

    /// <summary>Finds the item without its password, so finding it never asks the user for access to the secret.</summary>
    private static int FindItem( byte[] service, byte[] account, out nint item ) =>
        NativeMethods.FindItem( 0, ( uint ) service.Length, service, ( uint ) account.Length, account, 0, 0, out item );

    private static ( byte[] Service, byte[] Account ) Names( CredentialIdentity identity ) =>
        ( Encoding.UTF8.GetBytes( string.Join( CredentialIdentity.Separator, CredentialIdentity.Product, identity.Service ) ), Encoding.UTF8.GetBytes( identity.Account ) );

    /// <summary>
    /// The generic password functions of the Security framework. A null keychain is the user's default keychain, and a
    /// null password or item pointer asks for nothing back; their marshalling is generated at compile time.
    /// </summary>
    private static partial class NativeMethods
    {
        private const string Security = "/System/Library/Frameworks/Security.framework/Security";
        private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

        [ LibraryImport( Security ) ]
        internal static partial int SecKeychainFindGenericPassword( nint keychain, uint serviceLength, [ In ] byte[] service, uint accountLength, [ In ] byte[] account,
            out uint passwordLength, out nint password, out nint item );

        /// <summary>Finds the item without its password, so finding it never asks the user for access to the secret.</summary>
        [ LibraryImport( Security, EntryPoint = "SecKeychainFindGenericPassword" ) ]
        internal static partial int FindItem( nint keychain, uint serviceLength, [ In ] byte[] service, uint accountLength, [ In ] byte[] account,
            nint passwordLength, nint password, out nint item );

        [ LibraryImport( Security ) ]
        internal static partial int SecKeychainAddGenericPassword( nint keychain, uint serviceLength, [ In ] byte[] service, uint accountLength, [ In ] byte[] account,
            uint passwordLength, [ In ] byte[] password, out nint item );

        [ LibraryImport( Security ) ]
        internal static partial int SecKeychainItemModifyAttributesAndData( nint item, nint attributes, uint length, [ In ] byte[] data );

        [ LibraryImport( Security ) ]
        internal static partial int SecKeychainItemFreeContent( nint attributes, nint data );

        [ LibraryImport( Security ) ]
        internal static partial int SecKeychainItemDelete( nint item );

        [ LibraryImport( CoreFoundation ) ]
        internal static partial void CFRelease( nint item );
    }
}
