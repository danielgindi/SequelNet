using System.Text.Json;
using SequelNet.SchemaGenerator.VSIX;

namespace SequelNet.SchemaGenerator.Cli;

internal static class DocumentCommand
{
    public static async Task<int> RunAsync(TextReader input, TextWriter output, JsonSerializerOptions jsonOptions)
    {
        var exitCode = 0;
        while (await input.ReadLineAsync() is { } line)
        {
            DocumentResponse response;
            try
            {
                var request = JsonSerializer.Deserialize<DocumentRequest>(line, jsonOptions);
                response = await FormatAsync(request);
            }
            catch (Exception exception)
            {
                response = new DocumentResponse(false, null, [], [exception.Message]);
            }

            await output.WriteLineAsync(JsonSerializer.Serialize(response, jsonOptions));
            await output.FlushAsync();
            if (!response.Success)
                exitCode = 1;
        }

        return exitCode;
    }

    private static async Task<DocumentResponse> FormatAsync(DocumentRequest? request)
    {
        if (request?.Text == null || string.IsNullOrWhiteSpace(request.Path) || !Path.IsPathFullyQualified(request.Path))
            throw new ArgumentException("Provide document text and a fully qualified document path.");
        if (request.CaretOffset is not int caretOffset || caretOffset < 0 || caretOffset > request.Text.Length)
            throw new ArgumentException("Provide a caretOffset within the document text.");

        var documentPath = Path.GetFullPath(request.Path);
        var configs = new List<EditorConfigSource>();
        for (var directory = Path.GetDirectoryName(documentPath); directory != null; directory = Path.GetDirectoryName(directory))
        {
            var configPath = Path.Combine(directory, ".editorconfig");
            if (File.Exists(configPath))
                configs.Add(new EditorConfigSource(configPath, await File.ReadAllTextAsync(configPath)));
        }

        var edit = await GenerationEdit.CreateAsync(
            request.Text, 0, 0, caretOffset, documentPath, new EditorFormattingSettings(4, 4, false),
            configs, CancellationToken.None);
        var change = new GeneratedRegionChange(edit.Start, edit.Length, edit.Text);
        return new DocumentResponse(true, change, edit.Warnings, []);
    }

    private sealed record DocumentRequest(string? Path, string? Text, int? CaretOffset);

    private sealed record DocumentResponse(
        bool Success,
        GeneratedRegionChange? Edit,
        IReadOnlyList<string> Warnings,
        IReadOnlyList<string> Errors);
}
