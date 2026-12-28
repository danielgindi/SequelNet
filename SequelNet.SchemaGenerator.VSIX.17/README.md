# SequelNet Visual Studio extension

The extension runs out of process on .NET 10 and requires Visual Studio 2026
18.13 or later (18.x, x64). It retains the existing Marketplace identity,
generation command label, Edit menu entry, and Text Editor toolbar placement.
Visual Studio 2022 cannot load this migrated package.
Custom keyboard shortcuts or toolbar customizations tied to the old command's
GUID/ID may need to be assigned again; the new SDK uses its own command identity.

The command reads the active editor buffer, including unsaved changes. Select a
macro, place the caret inside one, or use a file containing exactly one macro.
Generation updates only the region directly following the macro, separated by
whitespace. Nonadjacent matching regions are rejected without changing code.
If Visual Studio loses the snapshot of the active view, the command looks up the
same open document and retries the view. A document snapshot can still be used
to generate from a single macro when the editor selection is unavailable.

## Formatting and undo

The extension formats the candidate generated region with Roslyn before asking
Visual Studio to replace any text. It uses the active editor's indentation size,
tab size, and tabs/spaces preference; the document's line endings; and ancestor
`.editorconfig` files, including unsaved `.editorconfig` editor buffers.
If Visual Studio cannot read an open `.editorconfig` snapshot, the command uses
the saved file.
Formatting changes outside the generated region are discarded.

The formatted replacement is submitted in one text `EditAsync` transaction.
The generated-code selection is then set using the returned editor snapshot in
a selection-only batch, which creates no text undo unit. One Undo restores the
previous text; Redo reapplies it. Returned snapshots are matched by stable view ID
and document URI, so split editors of the same file are not confused.
If the source snapshot becomes stale while generation or warnings are being
processed, Visual Studio can reject the edit instead of overwriting newer text.

The out-of-process SDK does not expose `Edit.FormatSelection`. Roslyn respects
the C# settings in `.editorconfig`; Visual Studio global C# formatting preferences
and third-party formatters are not mirrored. Put required formatting rules in
`.editorconfig` to make them consistent across the IDE and this extension.

The installed SDK rejects translated future positions inside `SetSelections`
with "Cannot compare TextPosition with line or character deltas." Selecting from
the actual post-edit snapshot avoids this SDK validation failure.

The Text Editor toolbar uses `guidStdEditor`
(`9adf33d0-8aad-11d0-b606-00a0c922e851`) with ID `0x000e`. The Edit menu uses
`guidSHLMainMenu` (`d309f791-903f-11d0-9efc-00a0c911004f`) with ID `0x0081`.
IDs are scoped by GUID; registering toolbar ID `0x000e` under the menu GUID
produces valid-looking metadata without a visible Text Editor toolbar command.

## Build and verify

From the repository root, with the .NET 10+ SDK and the Visual Studio extension
development workload installed, run:

```powershell
./SequelNet.SchemaGenerator.VSIX.17/Verify-Migration.ps1
```

This builds an unsigned Release VSIX, runs the generator/editor regression
tests, and checks the packaged identity, runtime, service registration, menu
and toolbar GUID/ID pairs, and formatter dependencies. It does not install the extension.
The package is written to:

```text
_Release/VSIX.17/net10.0-windows8.0/SequelNet.SchemaGenerator.VSIX.vsix
```

Normal builds retain the existing VS Code packaging hook. The verification
script sets `BuildVSCodeExtension=false` to validate only the Visual Studio
extension. Assembly signing remains enabled for normal builds; local verification
disables it because the .NET CLI cannot import the repository's PFX signing key.

## Visual Studio acceptance check

Set this project as the startup project and press F5 to deploy it to an
experimental Visual Studio instance. The live regression script requires its
process ID and rejects normal IDE processes:

```powershell
powershell.exe -NoProfile -STA -File ./SequelNet.SchemaGenerator.VSIX.17/Verify-Editor.ps1 -TestProcessId <experimental-process-id>
```

It creates an isolated scratch file and `.editorconfig`, invokes the actual
**Edit** menu item, and checks unsaved macro changes, formatting, selection,
exact source preservation, and one-step Undo/Redo. It closes only its scratch
editor and restores the previously active document. Pass `-CommandSurface Toolbar`
to verify the Text Editor toolbar button. Narrow toolbars can place the button
in the overflow menu.

For a manual check, use a scratch C# file without saving edits between generation
and the Undo/Redo checks:

1. Enable **View > Toolbars > Text Editor**. Confirm the generation command is
   present there and under **Edit**.
2. Enter the macro below, put the caret inside it, and invoke the toolbar command.
   Confirm the macro remains and a named generated region appears directly after
   it. Confirm the generated text is selected.
3. Undo once. Confirm the original buffer is restored. Redo once. Confirm the
   complete formatted region returns.
4. Change the macro's fields without saving, then generate again. Confirm the
   existing region is replaced, with surrounding hand-written code unchanged.
5. Select the whole macro comment and repeat. Repeat in a namespace, with CRLF
   and LF files, and with two-space and tab indentation settings.
6. Add `.editorconfig` C# brace and indentation rules, including an unsaved
   modification to that config. Confirm regeneration follows those rules.

```csharp
/*
Customer
customers
Id: PRIMARY KEY; INT;
Name: NVARCHAR(100);
*/
```

Generation markers and macro syntax are unchanged. Rollback consists of
reinstalling the previous VSIX; no generated-source migration is required.
