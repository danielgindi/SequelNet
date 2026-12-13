# SequelNet Schema Generator for VS Code

Select a SequelNet DAL macro in a C# document and run **SequelNet: Generate or Update DAL from Macro**. The macro remains in the document; generated code is stored immediately after it between `<sequelnet-generated>` markers and is safely replaced on subsequent runs.

The packaged extension includes the generator CLI and requires the .NET 10 runtime. To use a separately installed generator, install the CLI and ensure `sequelnet-schema-generator` is on `PATH`:

```powershell
dotnet tool install --global SequelNet.SchemaGenerator.Cli
```

Set `sequelnet.generatorCommand` to that command to override the bundled generator.

## Finding a macro

You can select a macro, place the cursor in its /* ... */ or consecutive // comment block, or leave the cursor elsewhere when the file has exactly one valid macro. A valid macro has class and table lines followed by at least one Column: ... line. If multiple macros exist, select one or place the cursor inside it.

## Release package

Use Node.js 22 or later and the .NET 10 SDK or later to build the extension:

```powershell
npm ci
npm test
npm run package
```

The package is written to `_Release/sequelnet-schema-generator-<version>.vsix`. The version comes from `package.json`. Packaging also checks the TypeScript source and publishes the bundled generator for .NET 10.

The `SequelNet.SchemaGenerator.VSCode` solution folder exposes the source, tests, build script, and manifests in Visual Studio. Build and test the extension with the npm commands above.

The npm override selects a patched `minimatch` version for `@vscode/vsce` until the packaging tool updates its dependency.

## Bundled generator

The packaged extension includes the SequelNet generator CLI and invokes it through the .NET 10 runtime. Users do not need to install the CLI as a global .NET tool. Set `sequelnet.generatorCommand` only to override the bundled executable with a custom generator.
