using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;
using Microsoft.VisualStudio.Extensibility.Documents;
using Microsoft.VisualStudio.Extensibility.Editor;
using Microsoft.VisualStudio.Extensibility.Shell;

namespace SequelNet.SchemaGenerator.VSIX;

[VisualStudioContribution]
internal sealed class GenerateCommand : Command
{
    public override CommandConfiguration CommandConfiguration => new("%SequelNet.GenerateCommand.DisplayName%")
    {
        Icon = new(ImageMoniker.KnownValues.Database, IconSettings.IconAndText),
        EnabledWhen = ActivationConstraint.ClientContext(ClientContextKey.Shell.ActiveEditorContentType, ".+")
    };

    public override async Task ExecuteCommandAsync(IClientContext context, CancellationToken cancellationToken)
    {
        var codeWasGenerated = false;
        try
        {
            using var textView = await context.GetActiveTextViewAsync(cancellationToken);
            if (textView == null)
                return;

            var document = textView.Document;
            var documentText = document.Text.CopyToString();
            var indentation = await textView.GetOptionValueAsync(
                new TextDocumentOption<int>("Tabs/IndentSize"), cancellationToken);
            var tabSize = await textView.GetOptionValueAsync(KnownDocumentOptions.TabSizeOption, cancellationToken);
            var spaces = await textView.GetOptionValueAsync(KnownDocumentOptions.ConvertTabsToSpacesOption, cancellationToken);
            var settings = new EditorFormattingSettings(
                Math.Max(1, indentation.ValueOrDefault(4)),
                Math.Max(1, tabSize.ValueOrDefault(4)),
                !spaces.ValueOrDefault(true));
            var documentPath = document.Uri.IsFile
                ? document.Uri.LocalPath
                : Path.Combine(Path.GetTempPath(), "SequelNet.Untitled.cs");
            IReadOnlyList<EditorConfigSource> configs = document.Uri.IsFile
                ? await ReadEditorConfigsAsync(documentPath, cancellationToken)
                : [];
            var edit = await GenerationEdit.CreateAsync(
                documentText,
                textView.Selection.Start.Offset,
                textView.Selection.Extent.Length,
                textView.Selection.ActivePosition.Offset,
                documentPath,
                settings,
                configs,
                cancellationToken);

            if (edit.Warnings.Count > 0)
                await Extensibility.Shell().ShowPromptAsync(
                    string.Join(Environment.NewLine, edit.Warnings), PromptOptions.OK, cancellationToken);

            // Formatting and replacement form one text undo unit. Use only real positions here:
            // the host's SetSelections validator cannot compare positions returned by Translate.
            var response = await Extensibility.Editor().EditAsync(batch =>
            {
                document.AsEditable(batch).Replace(new TextRange(document, edit.Start, edit.Length), edit.Text);
            }, cancellationToken);

            if (!response.Succeeded)
            {
                await Extensibility.Shell().ShowPromptAsync(
                    "Visual Studio could not complete the edit. Review the document before running the command again. " +
                    response.Message,
                    PromptOptions.OK,
                    cancellationToken);
                return;
            }

            codeWasGenerated = true;

            // Response keys are newly wrapped snapshots. Match the original editor's stable ID,
            // including split views of the same document, rather than object identity or active tab.
            var viewResult = response.TextViewEditResults?.FirstOrDefault(result =>
                result.Key.RpcContract.Id == textView.RpcContract.Id && result.Key.Uri == textView.Uri).Value;
            if (viewResult?.After is { } updatedView)
            {
                using (updatedView)
                {
                    var selectionResponse = await Extensibility.Editor().EditAsync(batch =>
                    {
                        var range = new TextRange(updatedView.Document, edit.Start, edit.Text.Length);
                        updatedView.AsEditable(batch).SetSelections([new Selection(range)]);
                    }, cancellationToken);

                    if (!selectionResponse.Succeeded)
                        await Extensibility.Shell().ShowPromptAsync(
                            "Code was generated, but the editor changed before its selection could be updated.",
                            PromptOptions.OK,
                            cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            var message = codeWasGenerated
                ? "Code was generated, but Visual Studio could not update its selection: "
                : "Failed to generate DAL code from script: ";
            await Extensibility.Shell().ShowPromptAsync(
                message + exception.Message,
                PromptOptions.OK,
                cancellationToken);
        }
    }

    private async Task<IReadOnlyList<EditorConfigSource>> ReadEditorConfigsAsync(
        string documentPath,
        CancellationToken cancellationToken)
    {
        var configs = new List<EditorConfigSource>();
        for (var directory = Path.GetDirectoryName(documentPath); directory != null; directory = Path.GetDirectoryName(directory))
        {
            var configPath = Path.Combine(directory, ".editorconfig");
            var openDocument = await Extensibility.Documents().GetOpenDocumentAsync(new Uri(configPath), cancellationToken);
            if (openDocument != null)
            {
                var snapshot = await openDocument.AsTextDocumentAsync(Extensibility, cancellationToken);
                if (snapshot != null)
                    configs.Add(new EditorConfigSource(configPath, snapshot.Text.CopyToString()));
            }
            else if (File.Exists(configPath))
            {
                configs.Add(new EditorConfigSource(configPath, await File.ReadAllTextAsync(configPath, cancellationToken)));
            }
        }
        return configs;
    }
}
