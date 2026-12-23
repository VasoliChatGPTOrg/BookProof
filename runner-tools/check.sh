#!/bin/bash
# check.sh: the pipeline's checks on one machine. Run it in the root of a BookProof checkout. Results go to $CHECKS (default ~/bookproof-checks).
#   check.sh setup                                  engine submodule, repository tools and the ReSharper command line tools (about 3 minutes)
#   check.sh quick                                  style, clones, workflow policies, module matrix, catalogs (about 40 s)
#   check.sh module <Name>[=<pattern>;<pattern>]…   Release build with analyzers, then the suite of tests/BookProof.<Name>.Tests
#   check.sh gui <pattern>…                         Release build of the GUI suite, then the checks that match (for example "*SecondSplitView")
#   check.sh single <pattern>…                      the same for the single view (phone, tablet and browser)
#   check.sh captures                               pictures of the GUI and their comparison with the approved ones
#   check.sh command-matrix [--check]               docs/design/workspaces-v17/command-matrix.md from the built GUI suite
#   check.sh inspect <base> <project>…              cleanup and scoped inspection of the .cs files that differ from <base>, then InspectCode of each project
#   check.sh all                                    everything: modules, captures, single view, GUI parts, quick checks, reduced editions (about an hour)
# A pattern matches the method name and has its wildcard only at the beginning or the end. A pattern without a match is ignored: read "Total:".
# Commands over two minutes belong in the background. Do not edit .cs files while a build, an inspection or "all" runs.
export DOTNET_ROOT=/opt/dotnet PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export CHECKS=${CHECKS:-$HOME/bookproof-checks}
[ -f BookProof.slnx ] || { echo "Run this in the root of a BookProof checkout."; exit 2; }
root=$PWD; here=$( cd "$( dirname "$0" )" && pwd ); start=$SECONDS; mkdir -p "$CHECKS"
plain() { sed 's/\x1b\[[0-9;]*m//g' "$@"; }
messages() { grep -aE '(error|warning) [A-Z]+[0-9]+' "$1" | sed "s|$root/||g; s/ \[.*//" | sort -u | head -"${2:-20}" | cut -c1-300; }

build() # <project or solution> <log> [option]…
{
  local project=$1 log=$2; shift 2
  dotnet build "$project" -c Release -nologo -v q -clp:NoSummary "$@" > "$log" 2>&1 </dev/null; local code=$?
  echo "== $project: build exit $code after $(( SECONDS - start )) s"; messages "$log"
  return $code
}

setup()
{
  git submodule update -q --init external/PeachPDF; echo "engine: $( git submodule status external/PeachPDF )"
  for tool in CodeStyle CodeMetrics Catalogs; do build tools/BookProof.$tool "$CHECKS/tool-$tool.log"; done
  [ -x "$CHECKS/resharper/jb" ] || dotnet tool install --tool-path "$CHECKS/resharper" JetBrains.ReSharper.GlobalTools --version 2026.3.0.2 --allow-roll-forward 2>&1 | tail -n 2
  echo "== setup after $(( SECONDS - start )) s"
}

quick()
{
  local out=$CHECKS/quick; mkdir -p "$out"
  ( dotnet tools/BookProof.CodeStyle/bin/Release/net11.0/BookProof.CodeStyle.dll --root . --check > "$out/style.txt" 2>&1; echo "style exit $?: $( tail -n 1 "$out/style.txt" | cut -c1-200 )" ) &
  ( dotnet tools/BookProof.CodeMetrics/bin/Release/net11.0/BookProof.CodeMetrics.dll clones > "$out/clones.txt" 2>&1; echo "clones exit $?: $( tail -n 2 "$out/clones.txt" | tr '\n' ' ' | cut -c1-260 )" ) &
  ( node --test .github/actions/verification-summary/*.test.cjs > "$out/policy.txt" 2>&1; echo "workflow policy exit $?: $( grep -E '^(#|ℹ) (pass|fail)' "$out/policy.txt" | tr '\n' ' ' )" ) &
  ( node scripts/module-matrix.cjs --check > "$out/matrix.txt" 2>&1; echo "module matrix exit $?: $( tail -n 1 "$out/matrix.txt" | cut -c1-200 )" ) &
  ( dotnet tools/BookProof.Catalogs/bin/Release/net11.0/BookProof.Catalogs.dll --check > "$out/catalogs.txt" 2>&1; echo "catalogs exit $?: $( tail -n 1 "$out/catalogs.txt" | cut -c1-200 )" ) &
  wait; echo "== quick at $( git rev-parse --short HEAD ) after $(( SECONDS - start )) s"
}

run() # <suite> <log> <pattern>…
{
  local suite=$1 log=$2; shift 2; local arguments=()
  for pattern in "$@"; do [ -n "$pattern" ] && arguments+=( -method "$pattern" ); done
  ( cd "tests/$suite/bin/Release/net11.0" && dotnet "$suite.dll" -noLogo -noColor "${arguments[@]}" ) > "$log" 2>&1 </dev/null
  plain "$log" | grep -aE '\[FAIL\]|Total:' -A 7 | grep -v '^ *at \|^--$' | sed "s|$root/||g" | cut -c1-520 | head -80
}

module()
{
  for entry in "$@"; do
    local name=${entry%%=*} patterns=${entry#"${entry%%=*}"} list; patterns=${patterns#=}
    build "tests/BookProof.$name.Tests" "$CHECKS/build-$name.log" || continue
    IFS=';' read -ra list <<< "$patterns"; run "BookProof.$name.Tests" "$CHECKS/run-$name.log" "${list[@]}"
  done
}

gui() { build tests/BookProof.App.Tests "$CHECKS/build-gui.log" && BOOKPROOF_CAPTURE_DIR=$CHECKS/captures run BookProof.App.Tests "$CHECKS/run-gui.log" "$@"; }

single()
{
  mkdir -p "$CHECKS/single"
  build tests/BookProof.SingleView.Tests "$CHECKS/build-single.log" && BOOKPROOF_SINGLE_VIEW_CAPTURES=$CHECKS/single run BookProof.SingleView.Tests "$CHECKS/run-single.log" "$@"
}

captures()
{
  local out=$CHECKS/gui; rm -rf "$out" "$out-differences"; mkdir -p "$out"
  ( cd tests/BookProof.App.Tests/bin/Release/net11.0
    dotnet BookProof.App.Tests.dll --capture-gui "$out" > "$out.log" 2>&1; echo "captured with exit $?: $( ls "$out" | wc -l ) files"
    dotnet BookProof.App.Tests.dll --compare-gui "$out" "$root/tests/BookProof.App.Tests/Baselines" "$out-differences" > "$out.compare.log" 2>&1; echo "compared with exit $?" )
  tail -n 12 "$out.compare.log" | cut -c1-300; grep -a FAIL "$out.log" | head -8 | cut -c1-300
  echo "== captures after $(( SECONDS - start )) s"
}

command-matrix()
{
  ( cd tests/BookProof.App.Tests/bin/Release/net11.0 && dotnet BookProof.App.Tests.dll --command-catalog "$CHECKS/command-catalog.json" > "$CHECKS/command-catalog.log" 2>&1 )
  dotnet tools/BookProof.CodeMetrics/bin/Release/net11.0/BookProof.CodeMetrics.dll command-matrix "$CHECKS/command-catalog.json" "$@" | tail -n 6 | cut -c1-300
}

modules()
{
  local out=$CHECKS/modules; rm -rf "$out"; mkdir -p "$out"
  build BookProof.slnx "$out/build.log" || return 1
  one() { run "$1" "$out/$1.log" > "$out/$1.txt"; echo "$1: $( plain "$out/$1.log" | grep -oE 'Total: .*' | head -n 1 )" >> "$out/results.txt"; grep -a '\[FAIL\]' "$out/$1.txt" | cut -c1-240 | head -8; }
  local suite
  for suite in $( ls -d tests/*.Tests tests/*.Contracts | xargs -n 1 basename | grep -vE '^BookProof\.(App|SingleView)\.Tests$' ); do
    while [ "$( jobs -rp | wc -l )" -ge 2 ]; do sleep 0.3; done
    one "$suite" &
  done
  wait
  node -e '
    const lines = require( "fs" ).readFileSync( process.argv[ 1 ], "utf8" ).trim().split( "\n" ); const sum = key => lines.reduce( ( n, line ) => n + Number( ( line.match( new RegExp( key + ": (\\d+)" ) ) || [ 0, 0 ] )[ 1 ] ), 0 );
    console.log( `${lines.length} suites, without a result: ${lines.filter( line => !line.includes( "Total:" ) ).map( line => line.split( ":" )[ 0 ] ).join( " " ) || "none"}; cases ${sum( "Total" )}, failed ${sum( "Failed" )}, errors ${sum( "Errors" )}, skipped ${sum( "Skipped" )}` );' "$out/results.txt"
  echo "== modules after $(( SECONDS - start )) s"
}

parts() # The three Linux parts of the GUI job in build.yml, at once. Tesseract is hidden, because the hosted runner has none.
{
  local out=$CHECKS/parts; rm -rf "$out"; mkdir -p "$out"
  [ -e /usr/bin/tesseract ] && mv /usr/bin/tesseract /usr/bin/tesseract.off
  trap '[ -e /usr/bin/tesseract.off ] && mv /usr/bin/tesseract.off /usr/bin/tesseract' EXIT
  part()
  {
    local checks; checks=$( sed -n '/^  gui-linux:/,/^    steps:/p' .github/workflows/build.yml | grep -A1 "shard: $1\$" | sed -n 's/.*checks: //p' )
    dotnet test tests/BookProof.App.Tests -c Release --no-build --results-directory "$out/part$1" --logger trx --filter "$checks" -- RunConfiguration.TreatNoTestsAsError=true > "$out/part$1.log" 2>&1
    echo "part $1 exit $? after $(( SECONDS - start )) s: $checks: $( grep -aE '^(Passed|Failed)!|Total tests|Failed: ' "$out/part$1.log" | tail -n 1 )"
    grep -a '\[FAIL\]\|^  Failed ' "$out/part$1.log" | cut -c1-240 | head -20
  }
  for number in 1 2 3; do part $number & done
  wait; echo "== GUI parts after $(( SECONDS - start )) s"
}

editions() # The reduced single-view editions, two at a time.
{
  local out=$CHECKS/editions; mkdir -p "$out"
  edition()
  {
    dotnet test tests/BookProof.SingleView.Tests -c Release -m:1 --artifacts-path "$out/without-$1" "-p:BookProofInclude$1=false" "-p:BuildVersion=0.0.1" --results-directory "$out/results-$1" > "$out/$1.log" 2>&1
    echo "without $1 exit $?: $( grep -aE 'Passed!|Failed!|error' "$out/$1.log" | sort -u | head -3 | cut -c1-240 | tr '\n' '|' )"; rm -rf "$out/without-$1"
  }
  edition Lexicon & edition Publishing & wait
  edition References & edition Zotero & wait
  echo "== editions after $(( SECONDS - start )) s"
}

inspect() # <base> <project>…
{
  local base=$1 out=$CHECKS/inspect include files; shift; rm -rf "$out"; mkdir -p "$out"
  files=$( git diff --name-only --no-renames --diff-filter=AM "$base" -- '*.cs' | sort -u ); [ -n "$files" ] || { echo "no .cs file differs from $base"; return; }
  include=$( echo "$files" | sed 's/^/**\//' | paste -sd ';' )
  dotnet build BookProof.slnx -c Debug -nologo -v q -clp:NoSummary > "$out/debug.log" 2>&1 </dev/null; echo "== Debug build exit $? after $(( SECONDS - start )) s"; messages "$out/debug.log"
  "$CHECKS/resharper/jb" cleanupcode BookProof.slnx "--profile=BookProof Safe" "--include=$include" --no-updates "--caches-home=$CHECKS/cache" > "$out/cleanup.log" 2>&1 </dev/null
  dotnet format style BookProof.slnx --no-restore --severity info --diagnostics IDE0001 IDE0002 IDE0004 IDE0005 IDE0047 --include $files > "$out/format.log" 2>&1 </dev/null
  echo "== cleanup after $(( SECONDS - start )) s; changed files now: $( git status --short | grep -vc '^??' )"
  "$CHECKS/resharper/jb" inspectcode BookProof.slnx --no-build --no-swea --severity=HINT "--include=$include" '--exclude=**/external/**;**/bin/**;**/obj/**' \
    "--caches-home=$CHECKS/cache" --format=Sarif "--output=$out/scoped.sarif" > "$out/scoped.log" 2>&1 </dev/null
  node "$here/findings.js" . "$out/scoped.sarif"; echo "== scoped inspection after $(( SECONDS - start )) s"
  local name folder solution
  for name in "$@"; do
    folder=src; case $name in *.Tests ) folder=tests;; esac
    solution=$root/.bookproof-local-swea-$name.slnx
    printf '<Solution>\n  <Project Path="%s" />\n</Solution>\n' "$folder/$name/$name.csproj" > "$solution"; cp BookProof.slnx.DotSettings "$solution.DotSettings"
    "$CHECKS/resharper/jb" inspectcode "$solution" --no-build --swea --severity=HINT '--exclude=**/external/**;**/bin/**;**/obj/**' \
      "--caches-home=$CHECKS/cache-$name" --format=Sarif "--output=$out/$name.sarif" > "$out/$name.log" 2>&1 </dev/null
    rm -rf "$solution" "$solution.DotSettings" "$CHECKS/cache-$name"; node "$here/findings.js" . "$out/$name.sarif" "$name"
  done
  echo "== inspection after $(( SECONDS - start )) s"
}

all()
{
  git log --oneline -1 | cat; modules || return 1
  captures; single; parts; quick; editions
  df -h / | tail -n 1 | awk '{ print $4 " of disk free" }'; echo "== everything at $( git rev-parse --short HEAD ) after $(( SECONDS - start )) s"
}

command=$1; shift
case $command in setup|quick|module|gui|single|captures|command-matrix|inspect|modules|parts|editions|all ) "$command" "$@";; * ) sed -n 2,14p "$0";; esac
