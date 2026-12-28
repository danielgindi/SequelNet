# SequelNet Schema Generator CLI

Reads a SequelNet macro from standard input and writes a JSON response containing generated code, warnings, and errors. See the repository [macro reference](../Macro%20Structure.MD) for the input syntax.

Install it from a package source:

```powershell
dotnet tool install --global SequelNet.SchemaGenerator.Cli
```

Use `--format-documents` to generate and format replacements with the same Roslyn
formatter used by the Visual Studio extension. Pass one JSON request per line
with `path` (an absolute C# file path), `text` (the source), and `caretOffset`
(a zero-based UTF-16 offset inside the macro). The response contains `success`,
`edit` (the start, length, and replacement text), `warnings`, and `errors`.
The CLI reads ancestor `.editorconfig` files and returns the edit without writing the source file.
