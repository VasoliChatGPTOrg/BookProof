// node check.cjs <tag> [block ...]: what is missing or wrong in the blocks of a language. "HINT" lines are only to be looked at.
// Spaces at the beginning and the end of a text are taken from English and written back into the block, because tools like to drop them.
const fs = require( 'node:fs' ), path = require( 'node:path' );
const root = __dirname, [ tag, ...wanted ] = process.argv.slice( 2 );
const blocks = fs.readdirSync( path.join( root, 'source' ) ).filter( name => /^\d\d\.txt$/.test( name ) ).map( name => name.slice( 0, 2 ) );
const items = text => ( text.match( /\{\{|\}\}|\{\d+[^{}]*\}/g ) ?? [] ).sort().join( ' ' );
const edges = ( text, english ) => english.trim() === '' ? english : english.match( /^\s*/ )[ 0 ] + text.trim() + english.match( /\s*$/ )[ 0 ];
const breaks = text => ( text.match( /\\n|\\t/g ) ?? [] ).join( '' );
const problems = [], hints = [], byEnglish = new Map();
let total = 0, done = 0, copied = 0;
for ( const block of wanted.length ? wanted.map( name => name.padStart( 2, '0' ) ) : blocks )
{
    const source = new Map();
    for ( const line of fs.readFileSync( path.join( root, 'source', block + '.txt' ), 'utf8' ).split( '\n' ) )
    {
        const [ number, key, english ] = line.split( '\t' );
        if ( english !== undefined ) source.set( number, { key, english } );
    }
    total += source.size;
    const file = path.join( root, tag, block + '.tsv' );
    if ( !fs.existsSync( file ) ) { problems.push( `${block}: the file ${tag}/${block}.tsv is missing` ); continue; }
    const seen = new Set(), before = fs.readFileSync( file, 'utf8' );
    const lines = before.replace( /\r/g, '' ).split( '\n' ).filter( line => line !== '' ).map( line =>
    {
        const at = line.indexOf( '\t' ), entry = source.get( line.slice( 0, at ) );
        if ( at < 0 && source.get( line.trim() )?.english.trim() === '' ) return `${line.trim()}\t${source.get( line.trim() ).english}`;
        return entry && ( line.slice( at + 1 ).trim() !== '' || entry.english.trim() === '' ) ? line.slice( 0, at + 1 ) + edges( line.slice( at + 1 ), entry.english ) : line;
    } );
    if ( lines.join( '\n' ) + '\n' !== before ) fs.writeFileSync( file, lines.join( '\n' ) + '\n' );
    for ( const line of lines )
    {
        const at = line.indexOf( '\t' ), number = line.slice( 0, at ), text = line.slice( at + 1 ), entry = source.get( number );
        const wrong = what => problems.push( `${block}/${number || line.slice( 0, 30 )}: ${what} | ${entry?.english ?? ''} | ${text}`.slice( 0, 330 ) );
        if ( at < 1 || !entry ) { wrong( 'this line has no number of this block' ); continue; }
        if ( seen.has( number ) ) { wrong( 'repeated number' ); continue; }
        seen.add( number );
        if ( text.trim() === '' && entry.english.trim() !== '' ) { wrong( 'empty' ); continue; }
        done ++;
        const { key, english } = entry;
        if ( items( text ) !== items( english ) ) wrong( `arguments differ, English has ${items( english ) || 'none'}` );
        if ( /[{}]/.test( text.replace( /\{\{|\}\}|\{\d+[^{}]*\}/g, '' ) ) ) wrong( 'single brace' );
        if ( breaks( text ) !== breaks( english ) ) wrong( 'line breaks or tabs differ' );
        if ( text.includes( '\t' ) ) wrong( 'a tab inside the translation' );
        if ( /[\u2066-\u2069]/.test( text ) ) wrong( 'isolates are added later, leave them out' );
        if ( /\b(?:Ctrl|Cmd|Alt)\+\w|Ctrl\/Cmd/.test( text ) ) wrong( 'spells out a shortcut' );
        if ( text === english ) copied ++;
        if ( english.endsWith( '…' ) !== /(…|⋯|\.\.\.|……)$/.test( text ) ) hints.push( `${block}/${number} ellipsis: ${english} | ${text}` );
        if ( english.length <= 24 && /^[\p{Script=Latin}\p{Script=Cyrillic}\p{Script=Greek}\P{L}]*$/u.test( text ) && text.length > english.length * 1.7 + 6 ) hints.push( `${block}/${number} long caption: ${english} | ${text}` );
        const same = byEnglish.get( english ) ?? byEnglish.set( english, new Map() ).get( english );
        same.set( text, [ ...( same.get( text ) ?? [] ), `${block}/${number}` ] );
    }
    const missing = [ ...source.keys() ].filter( number => !seen.has( number ) );
    if ( missing.length ) problems.push( `${block}: missing ${missing.length}: ${missing.slice( 0, 25 ).join( ' ' )}` );
}
for ( const [ english, texts ] of byEnglish ) if ( texts.size > 1 ) hints.push( `one English text, several translations: ${english} | ${[ ...texts ].map( ( [ text, where ] ) => `${text} (${where.join( ', ' )})` ).join( ' | ' )}` );
const share = tag === 'pcm' ? 0.25 : 0.1; // Nigerian Pidgin takes most of its technical words from English.
if ( copied > done * share ) problems.push( `${copied} of ${done} entries repeat English; at most ${share * 100} % may` );
console.log( problems.slice( 0, 60 ).join( '\n' ) );
console.log( hints.slice( 0, 60 ).map( hint => 'HINT ' + hint.slice( 0, 330 ) ).join( '\n' ) );
console.log( `${tag}: ${done} of ${total} entries, ${problems.length} problems, ${hints.length} hints, ${copied} equal to English` );
process.exitCode = problems.length ? 1 : 0;
if ( !problems.length && !wanted.length )
{
    // The finished language: one file by key, in the order of the list.
    const lines = [];
    let catalog = '';
    for ( const block of blocks )
    {
        const texts = new Map( fs.readFileSync( path.join( root, tag, block + '.tsv' ), 'utf8' ).replace( /\r/g, '' ).split( '\n' ).filter( line => line !== '' ).map( line => [ line.slice( 0, line.indexOf( '\t' ) ), line.slice( line.indexOf( '\t' ) + 1 ) ] ) );
        for ( const line of fs.readFileSync( path.join( root, 'source', block + '.txt' ), 'utf8' ).split( '\n' ) )
        {
            const [ number, key, english ] = line.split( '\t' );
            if ( english === undefined ) { catalog = line.startsWith( '# ' ) ? line.slice( 2 ) : catalog; continue; }
            lines.push( `${catalog}.${key}\t${texts.get( number )}` );
        }
    }
    fs.mkdirSync( path.join( root, 'done' ), { recursive: true } );
    fs.writeFileSync( path.join( root, 'done', tag + '.tsv' ), lines.join( '\n' ) + '\n' );
    console.log( `written: done/${tag}.tsv with ${lines.length} entries` );
}
