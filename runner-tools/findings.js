// findings.js <repository root> <report.sarif> [project]: lists the findings of an InspectCode report.
// With the name of a module, the rules that need its consumers outside are left out, as scripts/scoped-quality.cjs does.
const { readFileSync } = require( 'fs' ), { join, basename } = require( 'path' );
const [ root, file, project ] = process.argv.slice( 2 );
let results;
try { results = JSON.parse( readFileSync( file, 'utf8' ).replace( /^\uFEFF/, '' ) ).runs.flatMap( run => run.results || [] ); }
catch { console.log( `${basename( file )}: NO REPORT` ); process.exit( 1 ); }
const outside = project && !project.endsWith( '.Tests' )
    ? /const downstream = \[([\s\S]*?)\]/.exec( readFileSync( join( root, 'scripts/scoped-quality.cjs' ), 'utf8' ) )[ 1 ].match( /'([^']+)'/g ).map( rule => rule.slice( 1, -1 ) )
    : [];
const kept = results.filter( result => !outside.includes( result.ruleId ) );
console.log( `${basename( file )}: ${kept.length} findings${outside.length ? `, ${results.length - kept.length} more need the consumers outside the module` : ''}` );
for ( const result of kept.slice( 0, 60 ) )
{
    const place = result.locations?.[ 0 ]?.physicalLocation;
    console.log( `   ${result.ruleId} ${place?.artifactLocation?.uri}:${place?.region?.startLine ?? ''} ${( result.message?.text || '' ).slice( 0, 170 )}` );
}
