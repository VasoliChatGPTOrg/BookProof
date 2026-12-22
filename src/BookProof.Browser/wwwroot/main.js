import { dotnet } from './_framework/dotnet.js';

// The workspace makes room for the on-screen keyboard itself (#573). Without this, the browser reports no keyboard and moves the page instead.
if ('virtualKeyboard' in navigator) {
    navigator.virtualKeyboard.overlaysContent = true;
}

// Relative URLs keep the site working under a project path such as /BookProof/.
const runtime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = runtime.getConfig();
await runtime.runMain(config.mainAssemblyName, [globalThis.location.search]);
