#!/bin/bash
# sdk.sh: installs the SDK that global.json pins beside the ones in $DOTNET_ROOT (default /opt/dotnet), checked against Microsoft's SHA-512.
# Run it in the root of a BookProof checkout after a rebase, while nothing builds or tests there (about a minute). An installed SDK is left as it is.
set -eu
version=$( node -p 'JSON.parse( require( "fs" ).readFileSync( "global.json", "utf8" ) ).sdk.version' )
root=${DOTNET_ROOT:-/opt/dotnet}
[ -e "$root/sdk/$version/dotnet.dll" ] && { echo "SDK $version is installed in $root"; exit 0; }
work=$( mktemp -d ); feed=https://builds.dotnet.microsoft.com/dotnet/release-metadata/$( echo "$version" | cut -d. -f1,2 )/releases.json
curl -sS --fail -o "$work/releases.json" "$feed"
node -e '
const [ file, version ] = process.argv.slice( 1 );
const sdk = JSON.parse( require( "fs" ).readFileSync( file, "utf8" ) ).releases.flatMap( release => release.sdks ?? [ release.sdk ] ).find( item => item.version === version );
const archive = sdk.files.find( item => item.rid === "linux-x64" && item.name.endsWith( ".tar.gz" ) );
console.log( archive.url + "\n" + archive.hash );' "$work/releases.json" "$version" > "$work/source.txt"
curl -sS --fail -o "$work/sdk.tar.gz" "${SDK_ARCHIVE:-$( sed -n 1p "$work/source.txt" )}"
echo "$( sed -n 2p "$work/source.txt" )  $work/sdk.tar.gz" | sha512sum -c - > /dev/null
mkdir -p "$work/sdk" "$root"; tar -xzf "$work/sdk.tar.gz" -C "$work/sdk"
cp -a --remove-destination "$work/sdk/." "$root/"
rm -r "$work"
echo "SDK $version installed in $root: $( "$root/dotnet" --version ), runtimes $( ls "$root/shared/Microsoft.NETCore.App" | tr '\n' ' ' )"
