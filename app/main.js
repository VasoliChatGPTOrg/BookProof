import { dotnet } from './_framework/dotnet.js';

// Relative URLs keep the site working under a project path such as /BookProof/.
const runtime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = runtime.getConfig();
await runtime.runMain(config.mainAssemblyName, [globalThis.location.search]);
