using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace SequelNet.SchemaGenerator.VSIX;

internal sealed record EditorFormattingSettings(int IndentSize, int TabSize, bool UseTabs);

internal sealed record EditorConfigSource(string FilePath, string Text);

internal static class GeneratedCodeFormatter
{
    public static async Task<string> FormatAsync(
        string documentText,
        GeneratedRegionChange change,
        string documentPath,
        EditorFormattingSettings settings,
        IReadOnlyList<EditorConfigSource> editorConfigs,
        CancellationToken cancellationToken)
    {
        var candidateText = SourceText.From(
            documentText.Substring(0, change.Start) + change.Text +
            documentText.Substring(change.Start + change.Length));
        var generatedSpan = new TextSpan(change.Start, change.Text.Length);

        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("SequelNet editor formatting", LanguageNames.CSharp)
            .WithParseOptions(new CSharpParseOptions(LanguageVersion.Preview));
        var options = workspace.Options
            .WithChangedOption(FormattingOptions.IndentationSize, LanguageNames.CSharp, settings.IndentSize)
            .WithChangedOption(FormattingOptions.TabSize, LanguageNames.CSharp, settings.TabSize)
            .WithChangedOption(FormattingOptions.UseTabs, LanguageNames.CSharp, settings.UseTabs)
            .WithChangedOption(FormattingOptions.NewLine, LanguageNames.CSharp,
                documentText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
        project = project.Solution.WithOptions(options).GetProject(project.Id)!;

        foreach (var config in editorConfigs)
            project = project.AddAnalyzerConfigDocument(
                Path.GetFileName(config.FilePath), SourceText.From(config.Text), filePath: config.FilePath).Project;

        var document = project.AddDocument(Path.GetFileName(documentPath), candidateText, filePath: documentPath);
        var markerIndex = change.Text.IndexOf(GeneratedRegion.StartMarkerPrefix, StringComparison.Ordinal);
        var endMarkerIndex = change.Text.LastIndexOf(GeneratedRegion.EndMarker, StringComparison.Ordinal);
        var startAnnotation = new SyntaxAnnotation("SequelNetGeneratedStart");
        var endAnnotation = new SyntaxAnnotation("SequelNetGeneratedEnd");
        var markedRegion = false;
        if (markerIndex >= 0 && endMarkerIndex > markerIndex)
        {
            var root = (await document.GetSyntaxRootAsync(cancellationToken))!;
            var startMarker = root.FindTrivia(change.Start + markerIndex);
            var endMarker = root.FindTrivia(change.Start + endMarkerIndex);
            if (startMarker.IsKind(SyntaxKind.SingleLineCommentTrivia) &&
                endMarker.IsKind(SyntaxKind.SingleLineCommentTrivia))
            {
                root = root.ReplaceTrivia(new[] { startMarker, endMarker }, (original, rewritten) =>
                    rewritten.WithAdditionalAnnotations(original == startMarker ? startAnnotation : endAnnotation));
                document = document.WithSyntaxRoot(root);
                markedRegion = true;
            }
        }

        var formattedDocument = await Formatter.FormatAsync(
            document, generatedSpan, cancellationToken: cancellationToken);
        if (markedRegion)
        {
            var formattedRoot = (await formattedDocument.GetSyntaxRootAsync(cancellationToken))!;
            var startMarker = formattedRoot.GetAnnotatedTrivia(startAnnotation).Single();
            var endMarker = formattedRoot.GetAnnotatedTrivia(endAnnotation).Single();
            var formattedSource = await formattedDocument.GetTextAsync(cancellationToken);
            var ownsHeaderIndentation = markerIndex > 0 || change.Start == 0 ||
                documentText[change.Start - 1] == '\r' || documentText[change.Start - 1] == '\n';
            var start = ownsHeaderIndentation
                ? formattedSource.Lines.GetLineFromPosition(startMarker.SpanStart).Start
                : startMarker.SpanStart;

            // A whitespace change can span the macro and the first generated line. Extract the
            // annotated region instead of dropping that entire change or rewriting the macro.
            return change.Text.Substring(0, markerIndex) +
                formattedSource.ToString(TextSpan.FromBounds(start, endMarker.Span.End)) +
                change.Text.Substring(endMarkerIndex + GeneratedRegion.EndMarker.Length);
        }

        var changes = await formattedDocument.GetTextChangesAsync(document, cancellationToken);

        // A formatter may adjust trivia at the span's edges. Keep surrounding source byte-for-byte.
        var generatedChanges = changes.Where(edit =>
            edit.Span.Start >= generatedSpan.Start && edit.Span.End <= generatedSpan.End).ToArray();
        var formattedText = candidateText.WithChanges(generatedChanges);
        var lengthDelta = generatedChanges.Sum(edit => (edit.NewText?.Length ?? 0) - edit.Span.Length);
        return formattedText.ToString(new TextSpan(change.Start, change.Text.Length + lengthDelta));
    }
}
