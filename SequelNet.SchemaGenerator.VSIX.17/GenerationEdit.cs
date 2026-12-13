namespace SequelNet.SchemaGenerator.VSIX;

internal sealed record GenerationEdit(int Start, int Length, string Text, IReadOnlyList<string> Warnings)
{
    public static async Task<GenerationEdit> CreateAsync(
        string documentText,
        int selectionStart,
        int selectionLength,
        int caretOffset,
        string documentPath,
        EditorFormattingSettings settings,
        IReadOnlyList<EditorConfigSource> editorConfigs,
        CancellationToken cancellationToken)
    {
        string script;
        int macroEnd;
        if (selectionLength > 0)
        {
            script = MacroLocator.Normalize(documentText.Substring(selectionStart, selectionLength));
            macroEnd = selectionStart + selectionLength;
        }
        else
        {
            var macro = MacroLocator.Find(documentText, caretOffset);
            if (macro == null)
                throw new InvalidOperationException(
                    "Select a SequelNet macro, place the cursor inside one, or keep exactly one valid macro comment in the file.");

            script = macro.Script;
            macroEnd = macro.End;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var generated = GeneratorCore.GenerateDalClass(script);
        var change = GeneratedRegion.CreateOrUpdateAfterMacro(
            documentText, macroEnd, generated.Code, generated.Context.ClassName);

        // Never let a matching record name elsewhere claim hand-written or unrelated source.
        if (change.Start < macroEnd ||
            !string.IsNullOrWhiteSpace(documentText.Substring(macroEnd, change.Start - macroEnd)))
            throw new InvalidOperationException(
                "The generated region must directly follow its macro, separated only by whitespace. No code was changed.");

        var formattedText = await GeneratedCodeFormatter.FormatAsync(
            documentText, change, documentPath, settings, editorConfigs, cancellationToken);

        return new GenerationEdit(change.Start, change.Length, formattedText, generated.Warnings.ToArray());
    }

}
