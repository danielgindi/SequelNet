using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;
using Microsoft.VisualStudio.Extensibility.Documents;
using Microsoft.VisualStudio.Extensibility.Editor;
using Microsoft.VisualStudio.Extensibility.Shell;
using StreamJsonRpc;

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
            var (view, document) = await GetEditorSnapshotsAsync(context, cancellationToken);
            using var textView = view;
            if (document == null)
                return;

            var documentText = document.Text.CopyToString();
            var selection = textView?.Selection;
            if (selection == null && MacroLocator.Find(documentText, -1) == null)
                throw new InvalidOperationException(
                    "Visual Studio could not read the editor selection. Focus the source editor, select the macro, and try again.");

            var indentationOption = new TextDocumentOption<int>("Tabs/IndentSize");
            var indentation = textView != null
                ? await textView.GetOptionValueAsync(indentationOption, cancellationToken)
                : await document.GetEditorOptionValueAsync(indentationOption, cancellationToken);
            var tabSize = textView != null
                ? await textView.GetOptionValueAsync(KnownDocumentOptions.TabSizeOption, cancellationToken)
                : await document.GetEditorOptionValueAsync(KnownDocumentOptions.TabSizeOption, cancellationToken);
            var spaces = textView != null
                ? await textView.GetOptionValueAsync(KnownDocumentOptions.ConvertTabsToSpacesOption, cancellationToken)
                : await document.GetEditorOptionValueAsync(KnownDocumentOptions.ConvertTabsToSpacesOption, cancellationToken);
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
                selection?.Start.Offset ?? 0,
                selection?.Extent.Length ?? 0,
                selection?.ActivePosition.Offset ?? -1,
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
            if (textView == null)
                return;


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

    private async Task<(ITextViewSnapshot? View, ITextDocumentSnapshot? Document)> GetEditorSnapshotsAsync(
        IClientContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var view = await context.GetActiveTextViewAsync(cancellationToken);
            return (view, view?.Document);
        }
        catch (Exception exception) when (IsUnavailableEditorSnapshot(exception))
        {
            // Use the original command context to keep the edit tied to the invoked document.
            var documentUri = await context.GetActiveDocumentUriAsync(cancellationToken);
            var document = documentUri is { IsFile: true }
                ? await TryGetOpenTextDocumentAsync(new Uri(documentUri.LocalPath), cancellationToken)
                : null;
            if (document == null)
                throw new InvalidOperationException(
                    "Visual Studio could not read the source editor. Focus or reopen the source file and try again.",
                    exception);

            try
            {
                // Subscribing to the current document snapshot may make the original view available again.
                var view = await context.GetActiveTextViewAsync(cancellationToken);
                if (view != null)
                    return (view, view.Document);
            }
            catch (Exception retryException) when (IsUnavailableEditorSnapshot(retryException))
            {
            }

            return (null, document);
        }
    }

    private async Task<ITextDocumentSnapshot?> TryGetOpenTextDocumentAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            var openDocument = await Extensibility.Documents().GetOpenDocumentAsync(uri, cancellationToken);
            return openDocument == null
                ? null
                : await openDocument.AsTextDocumentAsync(Extensibility, cancellationToken);
        }
        catch (Exception exception) when (IsUnavailableEditorSnapshot(exception))
        {
            return null;
        }
    }

    private static bool IsUnavailableEditorSnapshot(Exception exception) =>
        exception is SnapshotVersionNotAvailableException ||
        exception is RemoteInvocationException or InvalidOperationException &&
        string.Equals(exception.Message, "Cannot subscribe to document, document is not open", StringComparison.Ordinal);

    private async Task<IReadOnlyList<EditorConfigSource>> ReadEditorConfigsAsync(
        string documentPath,
        CancellationToken cancellationToken)
    {
        var configs = new List<EditorConfigSource>();
        for (var directory = Path.GetDirectoryName(documentPath); directory != null; directory = Path.GetDirectoryName(directory))
        {
            var configPath = Path.Combine(directory, ".editorconfig");
            var snapshot = await TryGetOpenTextDocumentAsync(new Uri(configPath), cancellationToken);
            if (snapshot != null)
                configs.Add(new EditorConfigSource(configPath, snapshot.Text.CopyToString()));
            else if (File.Exists(configPath))
            {
                configs.Add(new EditorConfigSource(configPath, await File.ReadAllTextAsync(configPath, cancellationToken)));
            }
        }
        return configs;
    }
}
